using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record SwitchForm(string Operand, string Text)
{
    private const int ShownArms = 4;

    public static SwitchForm? From(ImmutableArray<BranchArm> arms, BranchOutcome last, RuleContext context)
    {
        ImmutableArray<TestedValue> tests = [.. arms.Select(arm => TestedValue.From(arm.Condition, context)).OfType<TestedValue>()];

        if (tests.Length != arms.Length || !TestOneValue(tests) || !Compile(tests, context))
            return null;

        return KeepTheirTypes([.. arms.Select(static arm => arm.Result), last.Value], context)
            ? Written(tests[0].Operand, [.. tests.Zip(arms, static (test, arm) => test.Pattern + " => " + RuleGuards.Shown(arm.Result))], last)
            : null;
    }

    private static SwitchForm Written(ExpressionSyntax operand, ImmutableArray<string> arms, BranchOutcome last)
    {
        IEnumerable<string> shown = arms.Length > ShownArms ? [.. arms.Take(ShownArms), "..."] : arms;

        return new(RuleGuards.Shown(operand), OperandSyntax.Primary(operand) + " switch { " + string.Join(", ", shown) + ", _ => " + last.Text + " }");
    }

    private static bool TestOneValue(ImmutableArray<TestedValue> tests) =>
        tests is [var first, ..]
        && RuleGuards.IsRepeatable(first.Operand)
        && tests.All(test => OperandSyntax.AreSame(first.Operand, test.Operand));

    private static bool Compile(ImmutableArray<TestedValue> tests, RuleContext context) =>
        context.Compiles(LanguageFeature.SwitchExpression)
        && (context.Compiles(LanguageFeature.RelationalPattern) || !tests.Any(static test => test.IsNewer));

    private static bool KeepTheirTypes(ImmutableArray<ExpressionSyntax> results, RuleContext context)
    {
        if (results.Any(static result => result is RefExpressionSyntax))
            return false;

        var structs = results.Select(context.TypeOf).Where(static type => type is { IsValueType: true }).Distinct(SymbolEqualityComparer.Default).Count();

        return structs <= 1 || context.ConvertedTypeOf(results[0]) is { IsValueType: true };
    }
}
