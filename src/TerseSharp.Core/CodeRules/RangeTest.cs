using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct RangeTest(ExpressionSyntax Value, SyntaxKind Operator, ExpressionSyntax Bound)
{
    private static readonly FrozenDictionary<SyntaxKind, string> Helpers = new Dictionary<SyntaxKind, string>
    {
        [SyntaxKind.LessThanToken] = "ThrowIfLessThan",
        [SyntaxKind.LessThanEqualsToken] = "ThrowIfLessThanOrEqual",
        [SyntaxKind.GreaterThanToken] = "ThrowIfGreaterThan",
        [SyntaxKind.GreaterThanEqualsToken] = "ThrowIfGreaterThanOrEqual",
        [SyntaxKind.EqualsEqualsToken] = "ThrowIfEqual",
        [SyntaxKind.ExclamationEqualsToken] = "ThrowIfNotEqual",
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<SyntaxKind, string> ZeroHelpers = new Dictionary<SyntaxKind, string>
    {
        [SyntaxKind.LessThanToken] = "ThrowIfNegative",
        [SyntaxKind.LessThanEqualsToken] = "ThrowIfNegativeOrZero",
        [SyntaxKind.EqualsEqualsToken] = "ThrowIfZero",
    }.ToFrozenDictionary();

    public string Helper => ZeroHelper ?? Helpers.GetValueOrDefault(Operator, "");

    public string Arguments => ZeroHelper is null
        ? RuleGuards.Shown(Value) + ", " + RuleGuards.Shown(Bound)
        : RuleGuards.Shown(Value);

    private string? ZeroHelper =>
        Bound is LiteralExpressionSyntax { Token.ValueText: "0" } ? ZeroHelpers.GetValueOrDefault(Operator) : null;

    public static ImmutableArray<RangeTest> Read(ExpressionSyntax condition) => ValueShapes.Bare(condition) switch
    {
        BinaryExpressionSyntax either when either.IsKind(SyntaxKind.LogicalOrExpression) => Both(Read(either.Left), Read(either.Right)),
        BinaryExpressionSyntax test => [new(test.Left, test.OperatorToken.Kind(), test.Right)],
        IsPatternExpressionSyntax test => ReadPattern(test.Expression, test.Pattern),
        _ => [],
    };

    public bool IsWhole(RuleContext context) =>
        context.TypeOf(Value) is { } value && context.TypeOf(Bound) is { } bound && Meets(value, bound, context);

    private static ImmutableArray<RangeTest> ReadPattern(ExpressionSyntax value, PatternSyntax pattern) => pattern switch
    {
        BinaryPatternSyntax either when either.IsKind(SyntaxKind.OrPattern) => Both(ReadPattern(value, either.Left), ReadPattern(value, either.Right)),
        RelationalPatternSyntax test => [new(value, test.OperatorToken.Kind(), test.Expression)],
        _ => [],
    };

    private static ImmutableArray<RangeTest> Both(ImmutableArray<RangeTest> left, ImmutableArray<RangeTest> right) =>
        left.IsEmpty || right.IsEmpty ? [] : [.. left, .. right];

    private static bool Meets(ITypeSymbol value, ITypeSymbol bound, RuleContext context) =>
        IsInteger(value) && IsInteger(bound) && ShareType(value, bound, context);

    private static bool IsInteger(ITypeSymbol type) => type.SpecialType is >= SpecialType.System_SByte and <= SpecialType.System_UInt64;

    private static bool ShareType(ITypeSymbol value, ITypeSymbol bound, RuleContext context) =>
        Widens(value, bound, context) || Widens(bound, value, context);

    private static bool Widens(ITypeSymbol from, ITypeSymbol target, RuleContext context) =>
        context.Model?.Compilation.HasImplicitConversion(from, target) is true;
}
