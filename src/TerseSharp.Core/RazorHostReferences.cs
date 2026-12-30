using System.Xml;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal static class RazorHostReferences
{
    public static async Task<string[]> OfAsync(string? projectPath, CancellationToken cancellationToken) =>
        projectPath is { Length: > 0 } && Path.GetDirectoryName(Path.GetFullPath(projectPath)) is { } folder && await ReadAsync(projectPath, cancellationToken).ConfigureAwait(false) is { } document
            ? [.. Included(document).Select(include => Path.GetFullPath(include.Replace('\\', '/'), folder))]
            : [];

    private static IEnumerable<string> Included(XDocument document) => document
        .Descendants()
        .Where(static item => item.Name.LocalName is "ProjectReference" && IsCertain(item))
        .Select(static item => item.Attribute("Include")?.Value)
        .OfType<string>()
        .SelectMany(static include => include.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static bool IsCertain(XElement item) =>
        item.AncestorsAndSelf().Concat(item.Elements()).All(static part => part.Attribute("Condition") is null && part.Name.LocalName is not ("Otherwise" or "Target"))
        && !References(item).Any(static output => string.Equals(output.Trim(), "false", StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> References(XElement item) => item.Attributes("ReferenceOutputAssembly")
        .Select(static metadata => metadata.Value)
        .Concat(item.Elements().Where(static metadata => metadata.Name.LocalName is "ReferenceOutputAssembly").Select(static metadata => metadata.Value));

    private static async Task<XDocument?> ReadAsync(string projectPath, CancellationToken cancellationToken)
    {
        try
        {
            return XDocument.Parse(await EncodedFile.TextAsync(projectPath, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }
}
