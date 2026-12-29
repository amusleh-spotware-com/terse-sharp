using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiBindableProperties
{
    private const string Suffix = "Property";

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.UiCode, [SyntaxKind.InvocationExpression], Mismatched)];

    private static ImmutableArray<RuleHit> Mismatched(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || CallSyntax.NameOf(call.Expression) is not ("Create" or "CreateAttached") || StoredIn(call) is not { } field)
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        if (context.SymbolOf(call) is not IMethodSymbol target || !RuleGuards.IsNamed(target.ContainingType, "Microsoft.Maui.Controls.BindableProperty"))
            return [];

        return [.. Misnamed(call, target, field, context), .. Misowned(call, target, field, context), .. UiPropertyDefaults.Mistyped(call, target, field, context)];
    }

    private static string? StoredIn(InvocationExpressionSyntax call) => call.Parent is EqualsValueClauseSyntax clause
        ? clause.Parent switch
        {
            VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax } field => field.Identifier.ValueText,
            PropertyDeclarationSyntax property => property.Identifier.ValueText,
            _ => null,
        }
        : null;

    private static ImmutableArray<RuleHit> Misnamed(InvocationExpressionSyntax call, IMethodSymbol target, string field, RuleContext context)
    {
        if (!field.EndsWith(Suffix, StringComparison.Ordinal) || !char.IsUpper(field[0]) || CallArguments.Find(call, target, "propertyName") is not { } given)
            return [];

        var expected = field[..^Suffix.Length];

        return context.ConstantOf(given).Value is string name && !name.Equals(expected, StringComparison.Ordinal)
            ? [new(field + " registers the name " + name + ", so XAML and bindings do not find it", "pass \"" + expected + "\" as its name") { At = given }]
            : [];
    }

    private static ImmutableArray<RuleHit> Misowned(InvocationExpressionSyntax call, IMethodSymbol target, string field, RuleContext context)
    {
        if (target.Name is not "Create" || CallArguments.Find(call, target, "declaringType") is not TypeOfExpressionSyntax given || UiTypes.Owner(call, context) is not { } owner)
            return [];

        return context.TypeOf(given.Type) is INamedTypeSymbol named && IsForeign(owner, named)
            ? [new(field + " is registered for " + named.Name + ", not for " + owner.Name, "pass typeof(" + owner.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + ")") { At = given }]
            : [];
    }

    private static bool IsForeign(INamedTypeSymbol owner, INamedTypeSymbol named) =>
        RuleGuards.IsOrDerivesFrom(owner, "Microsoft.Maui.Controls.BindableObject") && !RuleGuards.IsOrDerivesFrom(owner, RuleGuards.FullName(named));
}

internal static class UiPropertyDefaults
{
    public static ImmutableArray<RuleHit> Mistyped(InvocationExpressionSyntax call, IMethodSymbol target, string field, RuleContext context)
    {
        if (CallArguments.Find(call, target, "defaultValue") is not { } value || CallArguments.Find(call, target, "returnType") is not TypeOfExpressionSyntax held)
            return [];

        if (context.TypeOf(value) is not { } given || context.TypeOf(held.Type) is not { } wanted)
            return [];

        return IsKnown(given) && !Fits(given, wanted, context)
            ? [new("the default " + RuleGuards.Shown(value) + " of " + field + " is " + Named(given) + ", not " + Named(wanted), "write the default as " + Named(wanted) + ", the type initializer throws on any other type") { At = value }]
            : [];
    }

    private static bool IsKnown(ITypeSymbol given) => given is INamedTypeSymbol { SpecialType: SpecialType.System_String }
        or INamedTypeSymbol { IsValueType: true, OriginalDefinition.SpecialType: not SpecialType.System_Nullable_T };

    private static bool Fits(ITypeSymbol given, ITypeSymbol wanted, RuleContext context) =>
        wanted is ITypeParameterSymbol or IErrorTypeSymbol
        || context.Model?.Compilation.ClassifyConversion(given, wanted) is { IsIdentity: true } or { IsReference: true } or { IsBoxing: true } or { IsNullable: true };

    private static string Named(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
}
