using System.Collections.Concurrent;
using System.Xml;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal readonly record struct LinkedFiles(string[] Sources, string[] Open);

internal static class LinkedSources
{
    private const int MaxRemembered = 1024;
    private const int BufferSize = 4096;
    private static readonly string[] SharedNames = ["Directory.Build.props", "Directory.Build.targets"];
    private static readonly string[] ShippedFolders = ["$(MSBuildExtensionsPath", "$(MSBuildToolsPath", "$(MSBuildBinPath", "$(VSToolsPath", "$(NuGetPackageRoot", "$(NuGetRoot"];
    private static readonly ConcurrentDictionary<string, Remembered> Known = new(PathBoundary.Comparer);

    public static async Task<LinkedFiles> OfAsync(string project, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(project) ?? string.Empty;
        HashSet<string> read = [with(PathBoundary.Comparer)];
        List<LinkedItems> items = [];
        string[] files = [project, .. SharedNames.Select(name => Nearest(directory, name)).OfType<string>()];

        while (files is not [])
        {
            var linked = await Task.WhenAll(files.Where(read.Add).Select(file => LinkedAsync(new(file, directory), cancellationToken))).ConfigureAwait(false);

            items.AddRange(linked);
            files = [.. linked.SelectMany(static held => held.Imports)];
        }

        return new([.. items.SelectMany(static held => held.Sources)], [.. items.SelectMany(static held => held.Open)]);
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

    private static async Task<LinkedItems> LinkedAsync(ItemPaths paths, CancellationToken cancellationToken)
    {
        var written = await WrittenAsync(paths.HoldingFile, cancellationToken).ConfigureAwait(false);

        return new([.. written.Sources.SelectMany(paths.Sources)], [.. written.Imports.SelectMany(import => Imported(paths, import))], [.. written.Sources.Concat(written.Imports.Where(IsOwn)).Where(paths.IsOpen)]);
    }

    private static bool IsOwn(string import) =>
        !IsSharedAbove(import) && !Array.Exists(ShippedFolders, folder => import.Contains(folder, StringComparison.OrdinalIgnoreCase));

    private static bool IsSharedAbove(string import) =>
        import.Contains("OfFileAbove", StringComparison.OrdinalIgnoreCase) && Array.Exists(SharedNames, name => import.Contains(name, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<string> Imported(ItemPaths paths, string written)
    {
        if (!IsSharedAbove(written))
            return paths.Imports(written);

        var above = Path.GetDirectoryName(Path.GetDirectoryName(paths.HoldingFile)) ?? string.Empty;

        return SharedNames
            .Where(name => written.Contains(name, StringComparison.OrdinalIgnoreCase))
            .Select(name => Nearest(above, name))
            .OfType<string>();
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

    private readonly record struct LinkedItems(string[] Sources, string[] Imports, string[] Open);

    private readonly record struct Remembered(DateTime Stamp, WrittenItems Items);
}
