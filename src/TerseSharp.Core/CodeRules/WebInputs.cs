using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebInputs
{
    private const string FormFile = "Microsoft.AspNetCore.Http.IFormFile";

    public static bool IsText(ITypeSymbol? type) => type is { SpecialType: SpecialType.System_String }
        || RuleGuards.IsNamed(type, "System.Uri")
        || RuleGuards.IsNamed(type, "Microsoft.Extensions.Primitives.StringValues");

    public static bool IsFormFile(ITypeSymbol? type) => RuleGuards.IsOrDerivesFrom(type, FormFile);

    public static bool IsFromRequest(ExpressionSyntax value, RuleContext context) =>
        IsText(context.TypeOf(value)) && (value is ElementAccessExpressionSyntax looked ? IsRequestList(context.TypeOf(looked.Expression)) : IsSent(value, context));

    public static bool IsUploadName(ExpressionSyntax value, RuleContext context) =>
        context.SymbolOf(value) is IPropertySymbol { Name: "FileName" } name && IsFormFile(name.ContainingType);

    private static bool IsRequestList(ITypeSymbol? type) =>
        AspNetTypes.IsAny(type, "Microsoft.AspNetCore.Http.IQueryCollection", "Microsoft.AspNetCore.Http.IFormCollection");

    private static bool IsSent(ExpressionSyntax value, RuleContext context) => context.SymbolOf(value) switch
    {
        IParameterSymbol parameter => !WebBinding.IsConstrained(parameter) && WebBinding.IsBound(parameter, context),
        IPropertySymbol property => !WebBinding.IsConstrained(property) && IsSentProperty(value, property, context),
        _ => false,
    };

    private static bool IsSentProperty(ExpressionSyntax value, IPropertySymbol property, RuleContext context) =>
        WebBinding.HasSource(property) || IsUploadName(value, context) || IsModelField(value, property, context);

    private static bool IsModelField(ExpressionSyntax value, IPropertySymbol property, RuleContext context) =>
        property.SetMethod is not null && OwnerOf(value, context) is { } owner && WebBinding.IsModel(owner, context);

    private static IParameterSymbol? OwnerOf(ExpressionSyntax value, RuleContext context) =>
        value is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax model } ? context.SymbolOf(model) as IParameterSymbol : null;
}
