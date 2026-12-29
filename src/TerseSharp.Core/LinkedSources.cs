using System.Collections.Concurrent;
using System.Xml;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal static class LinkedSources
{
    private const int MaxRemembered = 1024;
    private const int BufferSize = 4096;
    private static readonly string[] SharedNames = ["Directory.Build.props", "Directory.Build.targets"];
    private static readonly ConcurrentDictionary<string, Remembered> Known = new(PathBoundary.Comparer);

    public static async Task<string[]> OfAsync(string project, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(project) ?? string.Empty;
        HashSet<string> read = [with(PathBoundary.Comparer)];
        List<string> sources = [];
        string[] files = [project, .. SharedNames.Select(name => Nearest(directory, name)).OfType<string>()];

        while (files is not [])
        {
            var linked = await Task.WhenAll(files.Where(read.Add).Select(file => LinkedAsync(new(file, directory), cancellationToken))).ConfigureAwait(false);

            sources.AddRange(linked.SelectMany(static items => items.Sources));
            files = [.. linked.SelectMany(static items => items.Imports)];
        }

        return [.. sources];
    }

    private static string? Nearest(string directory, string name)
    {
        for (var folder = directory; folder is { Length: > 0 }; folder = Path.GetDirectoryName(folder))
        {
            if (Path.Combine(folder, name) is var shared && File.Exists(shared))
                return shared;
        }

        return null;
    }

    private static async Task<WrittenItems> LinkedAsync(ItemPaths paths, CancellationToken cancellationToken)
    {
        var written = await WrittenAsync(paths.HoldingFile, cancellationToken).ConfigureAwait(false);

        return new([.. written.Sources.SelectMany(paths.Sources)], [.. written.Imports.SelectMany(paths.Imports)]);
    }

    private static async Task<WrittenItems> WrittenAsync(string file, CancellationToken cancellationToken)
    {
        var stamp = File.GetLastWriteTimeUtc(file);

        if (Known.TryGetValue(file, out var known) && known.Stamp == stamp)
            return known.Items;

        if (await ReadAsync(file, cancellationToken).ConfigureAwait(false) is not { } items)
            return new([], []);

        if (Known.Count >= MaxRemembered)
            Known.Clear();

        Known[file] = new(stamp, items);

        return items;
    }

    private static async Task<WrittenItems?> ReadAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var document = await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken).ConfigureAwait(false);

            return new(Values(document, "Compile", "Include"), Values(document, "Import", "Project"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    private static string[] Values(XDocument document, string element, string attribute) =>
    [
        .. document.Descendants()
            .Where(node => string.Equals(node.Name.LocalName, element, StringComparison.Ordinal))
            .Select(node => node.Attribute(attribute)?.Value)
            .OfType<string>()
            .SelectMany(static value => value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)),
    ];

    private readonly record struct WrittenItems(string[] Sources, string[] Imports);

    private readonly record struct Remembered(DateTime Stamp, WrittenItems Items);
}
