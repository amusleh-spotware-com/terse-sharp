using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiBitmaps
{
    private static readonly FrozenSet<string> ReadOnce = FrozenSet.Create(
        StringComparer.Ordinal,
        "UriSource",
        "StreamSource",
        "UriCachePolicy",
        "DecodePixelWidth",
        "DecodePixelHeight",
        "Rotation",
        "SourceRect",
        "CreateOptions",
        "CacheOption");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.UiCode, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Initialized),
        new(PolicyRule.UiCode, [SyntaxKind.SimpleAssignmentExpression], Assigned),
    ];

    public static bool IsImage(ExpressionSyntax value, RuleContext context) =>
        RuleGuards.IsNamed(context.TypeOf(value), "System.Windows.Media.Imaging.BitmapImage");

    public static string MemberOf(IdentifierNameSyntax use) =>
        use.Parent is MemberAccessExpressionSyntax access && access.Expression == use ? access.Name.Identifier.ValueText : "";

    private static ImmutableArray<RuleHit> Initialized(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax created || IgnoredIn(created) is not { } ignored)
            return [];

        return context.Model is null || IsImage(created, context) ? [Hit(ignored)] : [];
    }

    private static ImmutableArray<RuleHit> Assigned(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Left: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax image } set } || !ReadOnce.Contains(set.Name.Identifier.ValueText))
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return IsImage(image, context) && UiSyntax.CreatedLocal(image) is { } created && IsStillNew(created, image, context)
            ? [Hit(set.Name.Identifier.ValueText)]
            : [];
    }

    private static string? IgnoredIn(BaseObjectCreationExpressionSyntax created) => created.Initializer?.Expressions
        .OfType<AssignmentExpressionSyntax>()
        .Select(static set => CallSyntax.NameOf(set.Left))
        .FirstOrDefault(ReadOnce.Contains);

    private static bool IsStillNew(VariableDeclaratorSyntax created, IdentifierNameSyntax image, RuleContext context) => LocalUses
        .UsesOf(created, context)
        .Where(use => use.SpanStart < image.SpanStart)
        .All(static use => MemberOf(use) is not ("" or "BeginInit") && !ReadOnce.Contains(MemberOf(use)));

    private static RuleHit Hit(string property) =>
        new("a BitmapImage ignores " + property + " when it is set after the constructor", "start from new BitmapImage() and set it between BeginInit() and EndInit()");
}
