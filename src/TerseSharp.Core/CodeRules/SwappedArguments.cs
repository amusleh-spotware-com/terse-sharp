using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct ArgumentPair(int First, int Second);

internal static class SwappedArguments
{
    private static readonly FrozenSet<string> Interchangeable = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "left", "right", "first", "second");

    private static readonly ImmutableArray<string> Turning = ["Compare", "Swap", "Reverse", "Transpose", "Rotate", "Flip", "Invert", "Mirror"];

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.InvocationExpression, SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Swapped),
    ];

    private static ImmutableArray<RuleHit> Swapped(SyntaxNode node, RuleContext context)
    {
        var names = ArgumentsOf(node).Select(NameOf).ToArray();

        if (names.Count(static name => name.Length > 0) < 2)
            return [];

        if (context.Model is null)
            return [new("", "")];

        if (context.SymbolOf(node) is not IMethodSymbol method || Crossing(names, method.Parameters) is not { } pair || IsDeliberate(node, method, pair))
            return [];

        return [Hit(ArgumentsOf(node), method.Parameters, pair)];
    }

    private static RuleHit Hit(SeparatedSyntaxList<ArgumentSyntax> arguments, ImmutableArray<IParameterSymbol> parameters, ArgumentPair pair)
    {
        var first = RuleGuards.Shown(arguments[pair.First]);
        var second = RuleGuards.Shown(arguments[pair.Second]);

        return new(first + " is passed as " + parameters[pair.First].Name + " and " + second + " as " + parameters[pair.Second].Name, "swap " + first + " and " + second) { Advisory = true };
    }

    private static SeparatedSyntaxList<ArgumentSyntax> ArgumentsOf(SyntaxNode node) => node switch
    {
        InvocationExpressionSyntax call => call.ArgumentList.Arguments,
        BaseObjectCreationExpressionSyntax { ArgumentList: { } list } => list.Arguments,
        _ => default,
    };

    private static string NameOf(ArgumentSyntax argument)
    {
        var name = argument.NameColon is null ? ValueShapes.NameOf(argument.Expression) : "";

        return name.Length > 1 && !Interchangeable.Contains(name) ? name : "";
    }

    private static ArgumentPair? Crossing(string[] names, ImmutableArray<IParameterSymbol> parameters)
    {
        for (var first = 0; first < Math.Min(names.Length, parameters.Length); first++)
        {
            var own = parameters[first];
            var second = Array.FindIndex(names, first + 1, name => IsNamed(name, own));

            if (second > 0 && second < parameters.Length && IsExchange(names[first], own, parameters[second]))
                return new(first, second);
        }

        return null;
    }

    private static bool IsExchange(string name, IParameterSymbol own, IParameterSymbol other) =>
        IsNamed(name, other) && SymbolEqualityComparer.Default.Equals(own.Type, other.Type);

    private static bool IsNamed(string name, IParameterSymbol parameter) => string.Equals(name, parameter.Name, StringComparison.OrdinalIgnoreCase);

    private static bool IsDeliberate(SyntaxNode node, IMethodSymbol method, ArgumentPair pair)
    {
        var member = ValueShapes.MemberOf(node);
        var caller = member is MethodDeclarationSyntax declared ? declared.Identifier.ValueText : "";

        return string.Equals(caller, method.Name, StringComparison.Ordinal)
            || Turns(caller + " " + method.Name)
            || member.DescendantNodes().Any(other => IsStraight(ArgumentsOf(other), ArgumentsOf(node), pair));
    }

    private static bool Turns(string names) => Turning.Any(word => names.Contains(word, StringComparison.OrdinalIgnoreCase));

    private static bool IsStraight(SeparatedSyntaxList<ArgumentSyntax> other, SeparatedSyntaxList<ArgumentSyntax> swapped, ArgumentPair pair) =>
        other.Count == swapped.Count && ValueShapes.Same(other[pair.First], swapped[pair.Second]) && ValueShapes.Same(other[pair.Second], swapped[pair.First]);
}
