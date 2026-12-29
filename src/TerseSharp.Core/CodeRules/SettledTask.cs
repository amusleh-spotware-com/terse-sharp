using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SettledTask
{
    public static bool IsDone(ExpressionSyntax task, RuleContext context)
    {
        var origins = TaskOrigin.StepsOf(task, context);

        return origins.Any(origin => TaskOrigin.IsFinished(origin, context)) || IsGuarded(task) || IsAwaitedBefore(task, origins, context);
    }

    private static bool IsAwaitedBefore(ExpressionSyntax task, ImmutableArray<ExpressionSyntax> origins, RuleContext context) => SearchedIn(task)
        .DescendantNodes()
        .OfType<AwaitExpressionSyntax>()
        .Where(awaited => awaited.Span.End <= task.SpanStart && IsOnTheWay(awaited, task))
        .Any(awaited => Completes(CallSyntax.Unwrapped(awaited.Expression), origins, context));

    private static bool Completes(ExpressionSyntax awaited, ImmutableArray<ExpressionSyntax> origins, RuleContext context) =>
        SyntaxFactory.AreEquivalent(awaited, origins[0])
            || (Combined(awaited, context) is { } combined && combined.DescendantNodes().Any(part => origins.Any(origin => SyntaxFactory.AreEquivalent(origin, part))));

    private static InvocationExpressionSyntax? Combined(ExpressionSyntax awaited, RuleContext context)
    {
        var value = awaited is IdentifierNameSyntax name ? TaskOrigin.Introduced(name, context) : awaited;

        return value is InvocationExpressionSyntax call && CallSyntax.NameOf(call.Expression) is "WhenAll" or "WhenAny" ? call : null;
    }

    private static bool IsOnTheWay(AwaitExpressionSyntax awaited, SyntaxNode node) => awaited.Ancestors()
        .FirstOrDefault(static outer => outer is BlockSyntax { Parent: not TryStatementSyntax } or SwitchSectionSyntax or AnonymousFunctionExpressionSyntax or CompilationUnitSyntax)
        ?.Span.Contains(node.Span) is true;

    private static bool IsGuarded(ExpressionSyntax task) => SearchedIn(task)
        .DescendantNodes()
        .OfType<SimpleNameSyntax>()
        .Where(name => name.SpanStart < task.SpanStart && name.Identifier.ValueText is "IsCompleted" or "IsCompletedSuccessfully" or "Status")
        .Any(name => SyntaxFactory.AreEquivalent(SubjectOf(name), task));

    private static ExpressionSyntax? SubjectOf(SimpleNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Expression,
        NameColonSyntax => name.FirstAncestorOrSelf<IsPatternExpressionSyntax>()?.Expression,
        _ => null,
    };

    private static SyntaxNode SearchedIn(ExpressionSyntax task) =>
        task.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member and not GlobalStatementSyntax ? member : task.SyntaxTree.GetRoot();
}
