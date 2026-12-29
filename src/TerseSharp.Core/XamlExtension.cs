using System.Collections.Frozen;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal sealed partial record XamlExtension(string Name, string? Positional, IReadOnlyDictionary<string, string> Arguments)
{
    public string? Path => Positional ?? Argument("Path");

    public bool HasOwnSource => Arguments.ContainsKey("Source") || Arguments.ContainsKey("ElementName") || Arguments.ContainsKey("RelativeSource");

    public string? Argument(string name) => Arguments.GetValueOrDefault(name);

    public static XamlExtension? BindingOf(XAttribute target) => Parse(target.Value) is { Name: "Binding" } binding ? binding : null;

    public static XamlExtension? Parse(string? value)
    {
        if (value?.Trim() is not ['{', not '}', .., '}'] text)
            return null;

        var body = text.AsSpan(1, text.Length - 2).Trim();
        var end = body.IndexOfAnyWhiteSpace();

        return end < 0
            ? new(body.ToString(), null, FrozenDictionary<string, string>.Empty)
            : Read(body[..end].ToString(), body[end..].ToString());
    }

    private static XamlExtension Read(string name, string body)
    {
        string[] parts = [.. Part().Matches(body).Select(static match => match.Value.Trim()).Where(static part => part.Length > 0)];
        Dictionary<string, string> arguments = [with(parts.Length, StringComparer.Ordinal)];

        foreach (var match in parts.Select(static part => Assignment().Match(part)).Where(static match => match.Success))
            arguments[match.Groups[1].Value] = match.Groups[2].Value.Trim('\'');

        return new(name, parts is [var first, ..] && !Assignment().IsMatch(first) ? first : null, arguments);
    }

    [GeneratedRegex(@"^([\w.:]+)\s*=\s*(.*)$", RegexOptions.Singleline)]
    private static partial Regex Assignment();

    [GeneratedRegex(@"(?:\\.|'[^']*'|\{(?>\\.|[^{}\\]|(?<open>\{)|(?<-open>\}))*(?(open)(?!))\}|[^,{}'\\])+")]
    private static partial Regex Part();
}

internal static class XamlMarkup
{
    private static readonly FrozenSet<string> Frameworks = FrozenSet.Create(
        StringComparer.Ordinal,
        "http://schemas.microsoft.com/winfx/2006/xaml/presentation",
        "http://schemas.microsoft.com/netfx/2009/xaml/presentation",
        "https://github.com/avaloniaui");

    public static XNamespace Language { get; } = "http://schemas.microsoft.com/winfx/2006/xaml";

    public static bool IsFramework(XElement element) => Frameworks.Contains(element.Name.NamespaceName);

    public static bool IsProperty(XElement element) => element.Name.LocalName.Contains('.', StringComparison.Ordinal);

    public static bool IsTemplate(XElement element) => element.Name.LocalName.EndsWith("Template", StringComparison.Ordinal) && !IsProperty(element);

    public static string? KeyOf(XElement element) => element.Attribute(Language + "Key")?.Value;

    public static string? NameOf(XElement element) => (element.Attribute(Language + "Name") ?? element.Attribute("Name"))?.Value;

    public static XElement? Member(XElement element, string property) =>
        element.Elements().FirstOrDefault(child => child.Name.LocalName.EndsWith("." + property, StringComparison.Ordinal));

    public static IEnumerable<XElement> Content(XElement element) => element.Elements().Where(static child => !IsProperty(child));

    public static IEnumerable<XAttribute> Properties(XElement element) =>
        element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration && attribute.Name.NamespaceName.Length is 0);

    public static string Label(XElement element) => NameOf(element) is { } name ? element.Name.LocalName + "#" + name : element.Name.LocalName;
}
