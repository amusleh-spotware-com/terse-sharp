using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal static partial class XamlReferences
{
    public const string Id = "XAML014";

    public static IEnumerable<(XAttribute Target, string Key)> Read(XElement element) => XamlMarkup.Properties(element)
        .SelectMany(static target => StaticReference().Matches(target.Value).Select(match => (target, match.Groups[1].Value)));

    [GeneratedRegex(@"\{StaticResource\s+(?:ResourceKey\s*=\s*)?([^{}\s,]+)\s*\}")]
    private static partial Regex StaticReference();
}

internal static class XamlLateKeys
{
    public static IEnumerable<XamlFault> Judge(XamlSite site) => XamlReferences.Read(site.Element)
        .Where(reference => IsLate(site, reference.Key))
        .Select(static reference => XamlFault.Place(
            XamlReferences.Id,
            reference.Target,
            "reads '" + reference.Key + "' with StaticResource before the line that declares it, and that throws",
            "move the resource above its first use, or use DynamicResource"));

    private static bool IsLate(XamlSite site, string key) =>
        site.Page.Keys[key].FirstOrDefault() is { } declared && ComesAfter(site.Element, declared) && IsOnlyHere(site.Page, key);

    private static bool ComesAfter(XElement reader, XElement declared) =>
        XNode.CompareDocumentOrder(reader, declared) < 0 && !reader.Ancestors().Any(XamlMarkup.IsTemplate) && Reaches(reader, HostOf(declared.Parent));

    private static bool Reaches(XElement reader, XElement? host) => host is not null && reader.AncestorsAndSelf().Contains(host);

    private static bool IsOnlyHere(XamlPage page, string key) =>
        page.Graph.Value is { SkippedCount: 0 } graph && graph.Of(key).All(declaration => page.IsOwn(declaration.File));

    private static XElement? HostOf(XElement? holder) => holder switch
    {
        null => null,
        _ when IsResources(holder) => holder.Parent,
        { Name.LocalName: "ResourceDictionary", Parent: null } => holder,
        { Name.LocalName: "ResourceDictionary", Parent: { } outer } when IsResources(outer) => outer.Parent,
        _ => null,
    };

    private static bool IsResources(XElement holder) => holder.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal);
}

internal static class XamlThemeKeys
{
    private const string Themes = ".ThemeDictionaries";

    public static IEnumerable<XamlFault> Judge(XamlSite site) => XamlReferences.Read(site.Element)
        .Where(reference => !IsThemed(site.Element) && IsThemeKey(site.Page, reference.Key))
        .Select(static reference => XamlFault.Place(
            XamlReferences.Id,
            reference.Target,
            "reads the theme key '" + reference.Key + "' with StaticResource, which looks it up once and never follows the theme",
            "use DynamicResource"));

    private static bool IsThemeKey(XamlPage page, string key)
    {
        bool[] themed = [.. page.Keys[key].Select(IsThemed), .. Elsewhere(page, key)];

        return themed.Length > 0 && !themed.Contains(false);
    }

    private static IEnumerable<bool> Elsewhere(XamlPage page, string key) => page.Graph.Value is { } graph && graph.Of(key).Any(declaration => !page.IsOwn(declaration.File))
        ? graph.Files
            .Where(file => !page.IsOwn(file.Relative))
            .SelectMany(static file => file.Elements)
            .Where(fact => string.Equals(fact.Key, key, StringComparison.Ordinal))
            .Select(static fact => fact.Path.Contains(Themes, StringComparison.Ordinal))
        : [];

    private static bool IsThemed(XElement element) => element.Ancestors().Any(static scope => scope.Name.LocalName.EndsWith(Themes, StringComparison.Ordinal));
}
