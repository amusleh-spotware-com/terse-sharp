using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebBinding
{
    public const string PageModel = "Microsoft.AspNetCore.Mvc.RazorPages.PageModel";

    private static readonly FrozenSet<string> Sources = FrozenSet.Create(
        StringComparer.Ordinal,
        "FromQueryAttribute", "FromRouteAttribute", "FromFormAttribute", "FromBodyAttribute", "FromHeaderAttribute", "BindPropertyAttribute",
        "AsParametersAttribute", "SupplyParameterFromQueryAttribute", "SupplyParameterFromFormAttribute");

    private static readonly FrozenSet<string> Services = FrozenSet.Create(StringComparer.Ordinal, "FromServicesAttribute", "FromKeyedServicesAttribute");

    private static readonly FrozenSet<string> FormOnly = FrozenSet.Create(
        StringComparer.Ordinal,
        "RequiredAttribute", "MaxLengthAttribute", "MinLengthAttribute", "StringLengthAttribute", "LengthAttribute", "DataTypeAttribute", "UrlAttribute");

    public static bool HasSource(ISymbol symbol) => Has(symbol, Sources);

    public static bool IsConstrained(ISymbol symbol) => symbol.GetAttributes().Any(static attribute =>
        RuleGuards.IsOrDerivesFrom(attribute.AttributeClass, "System.ComponentModel.DataAnnotations.ValidationAttribute") && !FormOnly.Contains(attribute.AttributeClass!.Name));

    public static bool IsBound(IParameterSymbol parameter, RuleContext context) =>
        parameter.ContainingSymbol is IMethodSymbol target && !Has(parameter, Services) && IsHandler(parameter, target, context);

    public static bool IsModel(IParameterSymbol parameter, RuleContext context) =>
        parameter.Type.TypeKind is TypeKind.Class or TypeKind.Struct && IsBound(parameter, context) && IsFilled(parameter);

    private static bool IsFilled(IParameterSymbol parameter) =>
        parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } || HasSource(parameter);

    private static bool Has(ISymbol symbol, FrozenSet<string> names) =>
        symbol.GetAttributes().Any(attribute => attribute.AttributeClass is { Name: var name } && names.Contains(name));

    private static bool IsHandler(IParameterSymbol parameter, IMethodSymbol target, RuleContext context) => target.MethodKind switch
    {
        MethodKind.Ordinary => target is { DeclaredAccessibility: Accessibility.Public, IsStatic: false } && IsRouted(target),
        MethodKind.AnonymousFunction => IsMapped(parameter, context),
        _ => false,
    };

    private static bool IsRouted(IMethodSymbol target) => RuleGuards.IsOrDerivesFrom(target.ContainingType, AspNetTypes.ControllerBase)
        ? !BlazorTypes.Has(target, "Microsoft.AspNetCore.Mvc.NonActionAttribute")
        : target.Name.StartsWith("On", StringComparison.Ordinal) && RuleGuards.IsOrDerivesFrom(target.ContainingType, PageModel);

    private static bool IsMapped(IParameterSymbol parameter, RuleContext context) => parameter.DeclaringSyntaxReferences is [var declared]
        && MapCallOf(declared.GetSyntax(context.Token)) is { } call
        && AspNetTypes.IsDeclaredIn(context.SymbolOf(call), AspNetTypes.Builders);

    private static InvocationExpressionSyntax? MapCallOf(SyntaxNode parameter) =>
        parameter.FirstAncestorOrSelf<AnonymousFunctionExpressionSyntax>() is { Parent: ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call } } && CallSyntax.NameOf(call.Expression).StartsWith("Map", StringComparison.Ordinal)
            ? call
            : null;
}
