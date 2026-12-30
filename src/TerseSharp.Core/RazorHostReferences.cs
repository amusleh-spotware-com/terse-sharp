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
        item.AncestorsAndSelf().All(static part => part.Attribute("Condition") is null)
        && !item.Attributes("ReferenceOutputAssembly").Any(static output => string.Equals(output.Value, "false", StringComparison.OrdinalIgnoreCase));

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
