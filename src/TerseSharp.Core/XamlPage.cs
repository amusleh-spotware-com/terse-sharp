using System.Xml.Linq;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct XamlSite(XamlPage Page, XElement Element)
{
    public string Type => Element.Name.LocalName;

    public IPropertySymbol? Bound(XamlExtension binding) =>
        binding.HasOwnSource ? null : XamlTypes.Property(XamlContexts.TypeOf(Page, Element), binding.Path);
}

internal sealed record XamlPage(XamlDocument Document, string Relative)
{
    public const string Wpf = "wpf";

    public const string Avalonia = "avalonia";

    public const string WinUi = "winui";

    private static readonly Lazy<XamlResourceGraph?> Unindexed = new(value: null);

    public string Dialect { get; init; } = Document.Dialect;

    public XamlTypes? Types { get; init; }

    public Lazy<XamlResourceGraph?> Graph { get; init; } = Unindexed;

    public ILookup<string, XElement> Keys { get; } = Document.Document.Descendants()
        .Where(static element => XamlMarkup.KeyOf(element) is not null)
        .ToLookup(static element => XamlMarkup.KeyOf(element)!, StringComparer.Ordinal);

    public IEnumerable<XElement> Elements => Document.Document.Descendants().Where(XamlMarkup.IsFramework);

    public bool IsOwn(string file) => string.Equals(file, Relative, PathBoundary.Comparison);

    public XElement? Resource(string key) => Keys[key].ToArray() switch
    {
        [var only] => only,
        [] => Elsewhere(key),
        _ => null,
    };

    private XElement? Elsewhere(string key)
    {
        if (Graph.Value is not { } graph || graph.Of(key) is not [var only] || IsOwn(only.File))
            return null;

        var file = graph.Files.FirstOrDefault(candidate => string.Equals(candidate.Relative, only.File, StringComparison.Ordinal));

        return file is null
            ? null
            : graph.Document(file)?.Document.Descendants().FirstOrDefault(element => string.Equals(XamlMarkup.KeyOf(element), key, StringComparison.Ordinal));
    }
}

internal sealed record XamlHome(LoadedWorkspace? Workspace, Lazy<XamlResourceGraph?> Graph)
{
    public static XamlHome Create(LoadedWorkspace? workspace) => new(workspace, new(() => workspace?.Indexes.Xaml()));

    public async Task<XamlPage> OpenAsync(XamlDocument document, string relative, CancellationToken cancellationToken)
    {
        var owners = Workspace is { } loaded ? XamlOwners.Find(loaded.Solution, document.Path) : [];
        var page = new XamlPage(document, relative) { Dialect = XamlOwners.DialectOf(document.Dialect, owners), Graph = Graph };

        return NeedsTypes(page)
            ? page with { Types = await XamlTypes.LoadAsync(owners, cancellationToken).ConfigureAwait(false) }
            : page;
    }

    private static bool NeedsTypes(XamlPage page) => page.Dialect switch
    {
        XamlPage.Wpf => page.Elements.SelectMany(XamlMarkup.Properties).Any(static target => XamlTwoWay.IsTwoWay(target) || XamlBoolVisibility.IsCandidate(target)),
        XamlPage.WinUi => page.Elements.Attributes().Any(static target => target.Value.StartsWith("{x:Bind", StringComparison.Ordinal)),
        _ => false,
    };
}
