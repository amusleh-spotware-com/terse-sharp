using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class XamlObjectFormats
{
    public static IEnumerable<XamlFault> Judge(XamlSite site) => XamlDetachedBindings.IsColumn(site.Element)
        ? []
        : XamlMarkup.Properties(site.Element).Where(IsIgnored).Select(static target => XamlFault.Place(
            "XAML009",
            target,
            "formats " + target.Name.LocalName + " with StringFormat, which only a string property applies, so the raw value shows",
            Remedy(target.Name.LocalName)));

    private static bool IsIgnored(XAttribute target) =>
        target.Name.LocalName is "Content" or "Header" or "ToolTip" && XamlExtension.BindingOf(target)?.Argument("StringFormat") is not null;

    private static string Remedy(string property) => property is "ToolTip"
        ? "use a <ToolTip> element with ContentStringFormat"
        : "move the format to " + property + "StringFormat";
}

internal static class XamlBoolVisibility
{
    public static IEnumerable<XamlFault> Judge(XamlSite site) => XamlDetachedBindings.IsColumn(site.Element)
        ? []
        : XamlMarkup.Properties(site.Element).Where(IsCandidate).Select(target => Fault(site, target)).OfType<XamlFault>();

    public static bool IsCandidate(XAttribute target) =>
        target.Name.LocalName is "Visibility" && XamlExtension.BindingOf(target) is { } binding && !binding.Arguments.ContainsKey("Converter");

    private static XamlFault? Fault(XamlSite site, XAttribute target) => site.Bound(XamlExtension.BindingOf(target)!) is { } property && IsBool(property.Type)
        ? XamlFault.Place(
            "XAML010",
            target,
            "binds Visibility to the bool " + property.ContainingType.Name + "." + property.Name + ", which does not convert, so it stays visible",
            "add a BooleanToVisibilityConverter, or switch it with a DataTrigger")
        : null;

    private static bool IsBool(ITypeSymbol type) => type is { SpecialType: SpecialType.System_Boolean }
        or INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [{ SpecialType: SpecialType.System_Boolean }] };
}

internal static class XamlLocalValues
{
    public static IEnumerable<XamlFault> Judge(XamlSite site) => SettersOf(site.Element)
        .Select(setter => Beaten(site.Element, setter.Attribute("Property")?.Value))
        .OfType<XAttribute>()
        .Distinct()
        .Select(static local => XamlFault.Place(
            "XAML011",
            local,
            "sets " + local.Name.LocalName + " itself, which beats the trigger of its own style, so the trigger never shows",
            "move the value into a <Setter> of that style, above its triggers"));

    private static IEnumerable<XElement> SettersOf(XElement element) => XamlMarkup.Member(element, "Style")?.Elements()
        .SelectMany(static style => XamlMarkup.Member(style, "Triggers")?.Elements() ?? [])
        .SelectMany(static trigger => trigger.Elements().Concat(XamlMarkup.Member(trigger, "Setters")?.Elements() ?? []))
        .Where(static setter => setter.Name.LocalName is "Setter") ?? [];

    private static XAttribute? Beaten(XElement element, string? property) => property is null
        ? null
        : XamlMarkup.Properties(element).FirstOrDefault(local =>
            string.Equals(local.Name.LocalName, property, StringComparison.Ordinal)
            || string.Equals(element.Name.LocalName + "." + local.Name.LocalName, property, StringComparison.Ordinal));
}
