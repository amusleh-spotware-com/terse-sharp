namespace TerseSharp.Core;

public sealed record XamlStyle(string File, int Line, string? Key, string TargetType, string? BasedOn, string Scope);

public static class XamlStyleGraph
{
    public static XamlStyle? Of(string relative, XamlElementInfo element) =>
        IsStyle(element) && Target(element) is { Length: > 0 } target
            ? new XamlStyle(
                relative,
                element.Line,
                element.Key,
                Simple(target) ?? target,
                Simple(element.Attribute("BasedOn")),
                Scope(element))
            : null;

    public static Result<string> Render(XamlResourceGraph graph, string typeName, int maxResults)
    {
        var styles = graph.Styles;
        var target = Simple(typeName) ?? typeName;
        var applicable = styles.Where(style => string.Equals(style.TargetType, target, StringComparison.Ordinal)).ToArray();
        var response = new ResponseBuilder("xaml_styles", typeName);

        response.Summary(ResultCap.Shown(applicable.Length, maxResults), applicable.Length, "styles", "maxResults=");
        response.Note(string.Create(CultureInfo.InvariantCulture, $"scanned={graph.FileCount} files"));

        if (applicable.Length is 0)
            response.Line(string.Create(CultureInfo.InvariantCulture, $"no Style targets '{typeName}' in any XAML file under the workspace root"));

        foreach (var style in applicable
            .OrderBy(style => style.Key is null ? 0 : 1)
            .ThenBy(style => style.File, StringComparer.Ordinal)
            .Take(ResultCap.Shown(applicable.Length, maxResults)))
        {
            response.Line(Describe(style, graph));
        }

        return Result.Ok(response.ToString());
    }
    private static string? Target(XamlElementInfo element) =>
        element.Attribute("TargetType") ?? element.Attribute("DataType");

    private static bool IsStyle(XamlElementInfo element) =>
        element.TypeName is "Style" or "ControlTemplate" or "DataTemplate";

    private static string Scope(XamlElementInfo element) => element.Key is null ? "implicit" : "keyed";

    private static string Describe(XamlStyle style, XamlResourceGraph graph)
    {
        var chain = Chain(style, graph);
        var key = style.Key is null ? "-" : style.Key;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{style.File}:{style.Line}  HEURISTIC {style.Scope}  key={key}  targets={style.TargetType}{chain}");
    }

    private static string Chain(XamlStyle style, XamlResourceGraph graph)
    {
        var names = new List<string>();
        var current = style.BasedOn;
        var guard = 0;

        while (current is { Length: > 0 } && guard++ < 16 && !names.Contains(current, StringComparer.Ordinal))
        {
            names.Add(current);
            current = graph.BaseOf(current);
        }

        return names.Count is 0 ? string.Empty : "  basedOn=" + string.Join(" -> ", names);
    }

    private static string? Simple(string? value)
    {
        if (value is not { Length: > 0 })
            return null;

        var inner = value.Trim('{', '}').Trim();
        var last = inner.Split([' ', '	'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? inner;
        var separator = last.LastIndexOfAny(['.', ':']);

        return separator < 0 ? last : last[(separator + 1)..];
    }
}
