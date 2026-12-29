using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiWrites
{
    public static bool HasAny(SyntaxNode function) => function.DescendantNodes().Any(static node => node is AssignmentExpressionSyntax);

    public static AssignmentExpressionSyntax? First(IEnumerable<SyntaxNode> nodes, SyntaxNode function, RuleContext context) => UiSyntax.ReturnsToUi(function)
        ? null
        : nodes
            .OfType<AssignmentExpressionSyntax>()
            .Where(write => write.Parent is not InitializerExpressionSyntax && AsyncScope.FunctionOf(write) == function)
            .FirstOrDefault(write => UiTypes.IsThreadBound(context.SymbolOf(write.Left)) && UiSyntax.IsShared(write.Left, function, context));

    public static IEnumerable<SyntaxNode> After(AwaitExpressionSyntax awaited) => [.. Around(awaited), .. Behind(awaited)];

    private static IEnumerable<SyntaxNode> Around(AwaitExpressionSyntax awaited) => awaited
        .Ancestors()
        .TakeWhile(static outer => outer is not StatementSyntax)
        .OfType<AssignmentExpressionSyntax>()
        .Where(write => write.Right.Span.Contains(awaited.Span));

    private static IEnumerable<SyntaxNode> Behind(AwaitExpressionSyntax awaited)
    {
        if (awaited.FirstAncestorOrSelf<StatementSyntax>() is not { Parent: BlockSyntax block } statement)
            return [];

        SyntaxNode[] later = [.. block.Statements.Where(step => step.SpanStart > statement.SpanStart).SelectMany(static step => step.DescendantNodesAndSelf())];
        var next = later.OfType<AwaitExpressionSyntax>().FirstOrDefault()?.Span.End ?? int.MaxValue;

        return later.Where(part => part.SpanStart < next);
    }
}

internal static class UiStarts
{
    public static ImmutableArray<SyntaxKind> Lambdas { get; } =
        [SyntaxKind.SimpleLambdaExpression, SyntaxKind.ParenthesizedLambdaExpression, SyntaxKind.AnonymousMethodExpression];

    public static bool KeepsThread(SyntaxNode work, RuleContext context) => work.Parent switch
    {
        ArgumentSyntax { Parent: ArgumentListSyntax list } => list.Arguments.Any(argument => IsScheduler(argument.Expression, context)),
        AssignmentExpressionSyntax raised => IsSynchronized(raised, context),
        _ => false,
    };

    private static bool IsScheduler(ExpressionSyntax value, RuleContext context) =>
        CallSyntax.NameOf(value) is not "Default" && RuleGuards.IsOrDerivesFrom(context.TypeOf(value), "System.Threading.Tasks.TaskScheduler");

    private static bool IsSynchronized(SyntaxNode raised, RuleContext context) =>
        UiTypes.Owner(raised, context) is { } owner
        && owner.DeclaringSyntaxReferences.Any(static part => UiSyntax.Names(part.GetSyntax(), static name => name is "SynchronizingObject"));
}
