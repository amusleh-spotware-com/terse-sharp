using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class RazorValidationRoutes
{
    private static readonly FrozenDictionary<string, string> Types = new Dictionary<string, string>
    {
        [""] = "System.String",
        ["nonfile"] = "System.String",
        ["int"] = "System.Int32",
        ["long"] = "System.Int64",
        ["bool"] = "System.Boolean",
        ["float"] = "System.Single",
        ["double"] = "System.Double",
        ["decimal"] = "System.Decimal",
        ["datetime"] = "System.DateTime",
        ["guid"] = "System.Guid",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<RazorFinding> Judge(RazorValidationPage page) =>
        page.Component is { } component && !BlazorTypes.Declares(component, "SetParametersAsync")
            ? page.Document.Directives
                .Where(static directive => directive.Name is "page")
                .SelectMany(Segments)
                .Select(segment => Fault(component, segment)?.PlacedOn(page, segment.Line))
                .OfType<RazorFinding>()
            : [];

    private static IEnumerable<Segment> Segments(RazorDirective directive) => directive.Value
        .Split('{')
        .Skip(1)
        .Where(static text => text.Contains('}', StringComparison.Ordinal))
        .Select(text => Parsed(text[..text.IndexOf('}', StringComparison.Ordinal)], directive.Line));

    private static Segment Parsed(string text, int line)
    {
        var parts = text.Trim('*', '?', ' ').Split(':');

        return new(parts[0].Trim(), parts is [_, var constraint, ..] ? constraint.Trim() : "", line);
    }

    private static RazorFault? Fault(INamedTypeSymbol component, Segment segment) => PropertyOf(component, segment.Name) switch
    {
        null => null,
        { } property when BlazorTypes.Has(property, BlazorTypes.Parameter) => Mistyped(property, segment),
        { } property => TakesAnything(component)
            ? null
            : new("RZR011", segment.Name, "NOT_A_PARAMETER", "the route sets " + property.Name + ", which has no [Parameter] - InvalidOperationException on navigation"),
    };

    internal static IPropertySymbol? PropertyOf(INamedTypeSymbol component, string name) =>
        BlazorTypes.PropertiesOf(component).FirstOrDefault(property => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase));

    private static bool TakesAnything(INamedTypeSymbol component) =>
        RazorSemantics.Describe(component).Parameters.Any(static parameter => parameter.CaptureUnmatched);

    private static RazorFault? Mistyped(IPropertySymbol property, Segment segment)
    {
        if (!Types.TryGetValue(segment.Constraint, out var passed) || !IsWrong(property.Type, passed))
            return null;

        var shown = segment.Constraint is "" ? "string" : segment.Constraint;

        return new("RZR011", segment.Name, "ROUTE_TYPE", "the route passes " + shown + ", " + property.Name + " is " + property.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat) + " - InvalidOperationException on navigation");
    }

    private static bool IsWrong(ITypeSymbol declared, string passed)
    {
        var type = declared is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [var inner] } ? inner : declared;

        return (type.IsValueType || type.SpecialType is SpecialType.System_String) && !RuleGuards.IsNamed(type, passed);
    }

    private sealed record Segment(string Name, string Constraint, int Line);
}
