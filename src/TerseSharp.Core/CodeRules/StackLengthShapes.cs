using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StackLengthShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.StackAllocArrayCreationExpression], Allocated),
    ];

    private static ImmutableArray<RuleHit> Allocated(SyntaxNode node, RuleContext context)
    {
        if (node is not StackAllocArrayCreationExpressionSyntax { Type: ArrayTypeSyntax { RankSpecifiers: [{ Sizes: [var size] }] } type } made)
            return [];

        var names = StackBounds.NamesIn(size);

        if (names.IsEmpty || StackBounds.IsLimited(size, names))
            return [];

        if (context.Model is not null && !(IsOpen(made, context) && names.Any(name => IsUnlimited(name, context))))
            return [];

        var length = RuleGuards.Shown(size);

        return [new("stackalloc takes " + length + " elements and nothing limits it", FixFor(made, type.ElementType.ToString(), length, context))];
    }

    private static bool IsOpen(SyntaxNode made, RuleContext context) =>
        context.Model?.GetEnclosingSymbol(made.SpanStart, context.Token) is IMethodSymbol { MethodKind: not (MethodKind.LocalFunction or MethodKind.AnonymousFunction), DeclaredAccessibility: not Accessibility.Private };

    private static bool IsUnlimited(IdentifierNameSyntax name, RuleContext context) =>
        context.SymbolOf(name) is IParameterSymbol { Type: var type }
        && (type.SpecialType is SpecialType.System_Int32 or SpecialType.System_Int64 or SpecialType.System_UInt32 || IsMeasured(name));

    private static bool IsMeasured(IdentifierNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText is "Length" or "Count",
        ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } => CallSyntax.NameOf(call.Expression) is "GetByteCount" or "GetMaxByteCount",
        _ => false,
    };

    private static string FixFor(StackAllocArrayCreationExpressionSyntax made, string element, string length, RuleContext context) =>
        context.ConvertedTypeOf(made) is IPointerTypeSymbol
            ? "throw when " + length + " is above a fixed limit before you allocate"
            : length + " <= 256 ? stackalloc " + element + "[" + length + "] : new " + element + "[" + length + "]";
}

internal static class StackBounds
{
    public static ImmutableArray<IdentifierNameSyntax> NamesIn(ExpressionSyntax size) =>
        [.. Own(size).SelectMany(static name => LocalOrigins.DeclaredOnce(name)?.Initializer?.Value is { } origin ? Own(origin).Append(name) : [name])];

    public static bool IsLimited(ExpressionSyntax size, ImmutableArray<IdentifierNameSyntax> names) =>
        size.DescendantNodesAndSelf().Any(LimitSyntax.IsReduction)
        || ValueShapes.MemberOf(size).DescendantNodes().Any(node => LimitSyntax.IsLimit(node) && Mentions(node, names));

    private static IEnumerable<IdentifierNameSyntax> Own(ExpressionSyntax size) => size.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>();

    private static bool Mentions(SyntaxNode node, ImmutableArray<IdentifierNameSyntax> names) => node
        .DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Any(found => !IsMemberName(found) && names.Any(name => found.Identifier.ValueText.Equals(name.Identifier.ValueText, StringComparison.Ordinal)));

    private static bool IsMemberName(IdentifierNameSyntax name) => name.Parent is MemberAccessExpressionSyntax access && access.Name == name;
}

internal static class LimitSyntax
{
    public static bool IsLimit(SyntaxNode node) => node switch
    {
        _ when IsReduction(node) => true,
        BinaryExpressionSyntax test => IsUpperBound(test),
        IsPatternExpressionSyntax or SwitchExpressionSyntax or SwitchStatementSyntax => true,
        InvocationExpressionSyntax call => IsLimitName(CallSyntax.NameOf(call.Expression)),
        _ => false,
    };

    public static bool IsReduction(SyntaxNode node) =>
        node.Kind() is SyntaxKind.ModuloExpression or SyntaxKind.BitwiseAndExpression
        || (node is InvocationExpressionSyntax call && CallSyntax.NameOf(call.Expression) is "Min" or "Clamp");

    private static bool IsUpperBound(BinaryExpressionSyntax test) =>
        IsComparison(test) && test.Parent is not ForStatementSyntax && !TestsForEmpty(test);

    private static bool IsLimitName(string name) => name.StartsWith("ThrowIf", StringComparison.Ordinal) || TextChecks.IsCheckName(name);

    private static bool IsComparison(BinaryExpressionSyntax test) => test.Kind()
        is SyntaxKind.LessThanExpression or SyntaxKind.LessThanOrEqualExpression
        or SyntaxKind.GreaterThanExpression or SyntaxKind.GreaterThanOrEqualExpression
        or SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression;

    private static bool TestsForEmpty(BinaryExpressionSyntax test) => IsSmall(test.Left) || IsSmall(test.Right);

    private static bool IsSmall(ExpressionSyntax side) => side is LiteralExpressionSyntax { Token.Value: 0 or 1 or null };
}
