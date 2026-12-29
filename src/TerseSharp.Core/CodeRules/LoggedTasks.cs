using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LoggedTasks
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.InvocationExpression], Logged),
    ];

    private static ImmutableArray<RuleHit> Logged(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [_, _, ..] arguments } call || !ValueShapes.CalledName(call).StartsWith("Log", StringComparison.Ordinal))
            return [];

        if (context.Model is not null && context.SymbolOf(call)?.ContainingNamespace?.ToDisplayString() is not "Microsoft.Extensions.Logging")
            return [];

        return [.. arguments.Where(argument => context.Model is null || IsTask(context.TypeOf(argument.Expression))).Select(argument => Printed(argument, context))];
    }

    private static bool IsTask(ITypeSymbol? type) =>
        RuleGuards.IsOrDerivesFrom(type, "System.Threading.Tasks.Task")
        || (type is INamedTypeSymbol { Name: nameof(ValueTask) } && ValueKinds.IsSystem(type));

    private static RuleHit Printed(ArgumentSyntax argument, RuleContext context) => new(
        "the log prints the type name of " + RuleGuards.Shown(argument) + ", not its result",
        context.TypeOf(argument.Expression) is INamedTypeSymbol { IsGenericType: true } ? "await " + OperandSyntax.Primary(argument.Expression) : "log what you need from it, such as its Status")
    {
        At = argument,
    };
}
