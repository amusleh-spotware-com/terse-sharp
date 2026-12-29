using System.Collections.Immutable;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal sealed record XamlFault(string Id, int Line, string Element, string Message, string Fix)
{
    public bool Advisory { get; init; }

    public static XamlFault Place(string id, XObject node, string message, string fix) =>
        new(id, XamlDocument.Line(node), XamlMarkup.Label(node as XElement ?? node.Parent!), message, fix);

    public string Render(string relative) =>
        string.Create(CultureInfo.InvariantCulture, $"{relative}:{Line}  {Id}  {Element} {Message} - {Fix}");
}

internal static class XamlFaults
{
    private static readonly ImmutableArray<Func<XamlSite, IEnumerable<XamlFault>>> Wpf =
    [
        XamlInlineItems.Judge,
        XamlTwoWay.Judge,
        XamlDetachedBindings.Judge,
        XamlObjectFormats.Judge,
        XamlBoolVisibility.Judge,
        XamlLocalValues.Judge,
        XamlSharedControls.Judge,
        XamlGridCells.Judge,
        XamlLateKeys.Judge,
        XamlUnboundedLists.Judge,
        XamlUnwrappedText.Judge,
        XamlUnnamedButtons.Judge,
    ];

    private static readonly ImmutableArray<Func<XamlSite, IEnumerable<XamlFault>>> Avalonia =
    [
        XamlInlineItems.Judge,
        XamlSharedControls.Judge,
        XamlGridCells.Judge,
        XamlThemeKeys.Judge,
        XamlUnwrappedText.Judge,
        XamlUnnamedButtons.Judge,
    ];

    private static readonly ImmutableArray<Func<XamlSite, IEnumerable<XamlFault>>> WinUi = [XamlOneTimeBinds.Judge];

    public static async Task<IReadOnlyList<XamlFault>> ReadAsync(XamlHome home, XamlDocument document, string relative, CancellationToken cancellationToken) =>
        Judge(await home.OpenAsync(document, relative, cancellationToken).ConfigureAwait(false));

    public static async Task<List<(string File, XamlFault Fault)>> RefusedAsync(LoadedWorkspace workspace, IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        var home = XamlHome.Create(workspace);
        List<(string File, XamlFault Fault)> refused = [];

        foreach (var file in files)
        {
            if (workspace.Indexes.Markup(file) is not { IsOk: true, Value: { } document })
                continue;

            var faults = await ReadAsync(home, document, PositionFormat.Relative(workspace.Root, file), cancellationToken).ConfigureAwait(false);

            refused.AddRange(faults.Where(static fault => !fault.Advisory).Select(fault => (file, fault)));
        }

        return refused;
    }

    public static IReadOnlyList<XamlFault> Judge(XamlPage page)
    {
        var judges = JudgesOf(page.Dialect);

        return judges.IsEmpty
            ? []
            : [.. page.Elements.SelectMany(element => judges.SelectMany(judge => judge(new(page, element)))).OrderBy(static fault => fault.Line)];
    }

    private static ImmutableArray<Func<XamlSite, IEnumerable<XamlFault>>> JudgesOf(string dialect) => dialect switch
    {
        XamlPage.Wpf => Wpf,
        XamlPage.Avalonia => Avalonia,
        XamlPage.WinUi => WinUi,
        _ => [],
    };
}
