using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class NullForgivingFix
{
    private static readonly SymbolDisplayFormat Written =
        SymbolDisplayFormat.MinimallyQualifiedFormat.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public static string ForTarget(PostfixUnaryExpressionSyntax forgiven, RuleContext context) => TriedParameter(forgiven, context) is { } target
        ? "mark " + target.Name + " [MaybeNullWhen(false)] and assign default without the !"
        : "declare the target nullable and test it where it is read";

    public static RuleHit? HiddenItem(ExpressionSyntax operand, RuleContext context)
    {
        if (context.SymbolOf(operand) is not IMethodSymbol { ReturnNullableAnnotation: NullableAnnotation.NotAnnotated } || context.TypeOf(operand) is not { } type)
            return null;

        return ItemsOf(type).FirstOrDefault(static item => item is { IsValueType: false, NullableAnnotation: NullableAnnotation.Annotated }) is { } item
            ? new(
                "hides with ! that " + OperandSyntax.OneLine(operand) + " is of type " + type.ToDisplayString(Written),
                "make the type true, for a sequence with OfType<" + item.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(Written) + ">() instead of a Where that drops null")
            : null;
    }

    public static string ForValue(PostfixUnaryExpressionSyntax forgiven, RuleContext context)
    {
        var shown = RuleGuards.Shown(forgiven.Operand);

        if (RuleGuards.HasOwnEquality(context.TypeOf(forgiven.Operand)))
            return "test " + shown + " == null first - its type defines ==, and a pattern would skip that";

        if (!IsInStatement(forgiven))
            return "(" + shown + " ?? throw new InvalidOperationException(\"...\"))" + (PatternConstant.IsNullable(context.TypeOf(forgiven.Operand)) ? " in place of " + shown + "!.Value" : "");

        return context.Compiles(LanguageFeature.RelationalPattern)
            ? "if (" + shown + " is not { } value) return or throw, then use value"
            : "if (!(" + shown + " is { } value)) return or throw, then use value";
    }

    private static bool IsInStatement(PostfixUnaryExpressionSyntax forgiven) => forgiven
        .Ancestors()
        .FirstOrDefault(static node => node is StatementSyntax or ArrowExpressionClauseSyntax or LambdaExpressionSyntax or QueryExpressionSyntax or MemberDeclarationSyntax) is StatementSyntax;

    private static IParameterSymbol? TriedParameter(PostfixUnaryExpressionSyntax forgiven, RuleContext context) =>
        forgiven.Parent is AssignmentExpressionSyntax assigned
        && context.SymbolOf(assigned.Left) is IParameterSymbol { RefKind: RefKind.Out, ContainingSymbol: IMethodSymbol { ReturnType.SpecialType: SpecialType.System_Boolean } } target
        && context.Resolves("System.Diagnostics.CodeAnalysis.MaybeNullWhenAttribute")
            ? target
            : null;

    private static ImmutableArray<ITypeSymbol> ItemsOf(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol array => [array.ElementType],
        INamedTypeSymbol named => named.TypeArguments,
        _ => [],
    };
}
