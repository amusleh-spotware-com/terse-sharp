using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class RazorValidationValidators
{
    public static RazorFault? Fault(RazorValidationPage page, RazorElement form) =>
        IsValidating(form) && RuledProperty(page, form) is { } property && !IsValidated(page.Tags, form)
            ? new("RZR017", form.TagName + ".Model", "MISSING_VALIDATOR", property.ContainingType.Name + "." + property.Name + " has a validation attribute that nothing checks - add <DataAnnotationsValidator /> inside the form")
            : null;

    private static bool IsValidating(RazorElement form) =>
        form.Attribute("OnValidSubmit") is not null || form.Attribute("OnInvalidSubmit") is not null;

    private static IPropertySymbol? RuledProperty(RazorValidationPage page, RazorElement form) =>
        form.Attribute("Model") is { } model && TypeOf(page.Member(model.Expression.Trim())) is INamedTypeSymbol type
            ? BlazorTypes.PropertiesOf(type).FirstOrDefault(static property => property.GetAttributes().Any(IsRule))
            : null;

    private static ITypeSymbol? TypeOf(ISymbol? member) => member switch
    {
        IPropertySymbol property => property.Type,
        IFieldSymbol field => field.Type,
        _ => null,
    };

    private static bool IsRule(AttributeData attribute) =>
        attribute.AttributeClass is { Name: not "DataTypeAttribute" } type && RuleGuards.IsOrDerivesFrom(type, "System.ComponentModel.DataAnnotations.ValidationAttribute");

    private static bool IsValidated(RazorTags tags, RazorElement form) =>
        tags.ComponentsIn(form).Any(element => element.TagName.EndsWith("Validator", StringComparison.Ordinal) || !tags.IsBuiltIn(element));
}
