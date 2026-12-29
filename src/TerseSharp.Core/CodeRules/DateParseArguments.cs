using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record DateParseArguments(ImmutableArray<ArgumentSyntax> Texts, ArgumentSyntax? Style, ArgumentSyntax? Output)
{
    public bool NamesCulture { get; init; }

    public static DateParseArguments Split(InvocationExpressionSyntax call, RuleContext context)
    {
        var arguments = call.ArgumentList.Arguments;
        var texts = StringCalls.NameOf(call).EndsWith("Exact", StringComparison.Ordinal) ? 2 : 1;

        return new([.. arguments.Take(texts)], arguments.FirstOrDefault(argument => IsStyle(argument, context)), arguments.FirstOrDefault(IsOutput))
        {
            NamesCulture = arguments.Any(argument => IsCulture(argument, context)),
        };
    }

    private static bool IsStyle(ArgumentSyntax argument, RuleContext context) =>
        RuleGuards.IsNamed(context.ConvertedTypeOf(argument.Expression), "System.Globalization.DateTimeStyles");

    private static bool IsOutput(ArgumentSyntax argument) => argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword);

    private static bool IsCulture(ArgumentSyntax argument, RuleContext context) =>
        RuleGuards.IsOrDerivesFrom(context.ConvertedTypeOf(argument.Expression), "System.IFormatProvider") && !context.ConstantOf(argument.Expression).HasValue;
}
