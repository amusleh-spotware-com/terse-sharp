using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ProcessOutput
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SuspiciousCode, [SyntaxKind.AddAssignmentExpression], SharedBuilder),
    ];

    private static ImmutableArray<RuleHit> SharedBuilder(SyntaxNode node, RuleContext context)
    {
        if (Handler(node, "ErrorDataReceived") is not { } errors || OutputHandler(node) is not { } output)
            return [];

        if (HasLock(errors) || HasLock(output))
            return [];

        var filled = Filled(output).ToArray();
        var shared = Filled(errors).FirstOrDefault(target => filled.Any(other => ValueShapes.Same(other, target)) && IsBuilder(target, context));

        return shared is null
            ? []
            : [new(RuleGuards.Shown(shared) + " is filled by both output handlers, which run on different threads", "give each handler its own StringBuilder, or append under one lock")];
    }

    private static AnonymousFunctionExpressionSyntax? Handler(SyntaxNode node, string source) =>
        node is AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax target, Right: AnonymousFunctionExpressionSyntax handler }
        && string.Equals(target.Name.Identifier.ValueText, source, StringComparison.Ordinal)
            ? handler
            : null;

    private static AnonymousFunctionExpressionSyntax? OutputHandler(SyntaxNode node) => ValueShapes.MemberOf(node)
        .DescendantNodes()
        .Where(static other => other.IsKind(SyntaxKind.AddAssignmentExpression))
        .Select(static other => Handler(other, "OutputDataReceived"))
        .FirstOrDefault(static handler => handler is not null);

    private static bool HasLock(AnonymousFunctionExpressionSyntax handler) => handler.DescendantNodes().Any(static node => node is LockStatementSyntax);

    private static IEnumerable<ExpressionSyntax> Filled(AnonymousFunctionExpressionSyntax handler) => handler
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Select(static call => call.Expression)
        .OfType<MemberAccessExpressionSyntax>()
        .Where(static access => access.Name.Identifier.ValueText.StartsWith("Append", StringComparison.Ordinal))
        .Select(static access => access.Expression);

    private static bool IsBuilder(ExpressionSyntax target, RuleContext context) =>
        context.Model is null || RuleGuards.IsNamed(context.TypeOf(target), "System.Text.StringBuilder");
}
