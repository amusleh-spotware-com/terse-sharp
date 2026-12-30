using System.Collections.Concurrent;
using System.Xml;
using System.Xml.Linq;

namespace TerseSharp.Core;

internal readonly record struct LinkedFiles(string[] Sources, string[] Open, string[] Unread)
{
    public string[] Probed { get; init; } = [];
}

internal static class LinkedSources
{
    private const int MaxRemembered = 1024;
    private const int BufferSize = 4096;
    private static readonly string[] SharedNames = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"];
    private static readonly string[] ShippedFolders = ["$(MSBuildExtensionsPath", "$(MSBuildToolsPath", "$(MSBuildBinPath", "$(VSToolsPath", "$(NuGetPackageRoot", "$(NuGetRoot"];
    private static readonly ConcurrentDictionary<string, Remembered> Known = new(PathBoundary.Comparer);

    public static async Task<LinkedFiles> OfAsync(string project, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(project) ?? string.Empty;
        List<HeldFile> held = [];
        var properties = KnownProperties.From([]);
        string[] roots = [project, project + ".user", .. SharedNames.Select(name => Nearest(directory, name)).OfType<string>()];
        WrittenImport[] next = [.. roots.Where(File.Exists).Select(static file => new WrittenImport(file, true))];

        while (next is not [])
        {
            held.AddRange(await Task.WhenAll(next.Select(import => HeldAsync(import, directory, cancellationToken))).ConfigureAwait(false));
            properties = KnownProperties.From(held.SelectMany(static file => file.Properties));
            next = [.. held.SelectMany(file => Imported(file, properties)).DistinctBy(static import => import.Path, PathBoundary.Comparer).Where(import => !held.Exists(file => PathBoundary.Comparer.Equals(file.Paths.HoldingFile, import.Path)))];
        }

        return new(
            [.. held.SelectMany(file => file.Written.Sources.SelectMany(source => file.Sources(source, properties)).SelectMany(file.Paths.Sources))],
            [.. held.SelectMany(file => Unresolved(file, properties))],
            [.. held.Where(static file => file.Written.IsUnread).Select(static file => file.Paths.HoldingFile)])
        {
            Probed = [.. held.SelectMany(file => file.Probed(properties))],
        };
    }

    private static async Task<HeldFile> HeldAsync(WrittenImport import, string directory, CancellationToken cancellationToken) =>
        new(new(import.Path, directory), await WrittenAsync(import.Path, cancellationToken).ConfigureAwait(false), import.IsFixed);

    private static IEnumerable<string> Unresolved(HeldFile file, KnownProperties properties) =>
    [
        .. file.Written.Sources.SelectMany(written => file.Sources(written, properties).Where(source => file.Paths.IsOpen(source) || (file.Paths.IsOpen(written) && !file.Paths.Sources(source).Any()))),
        .. file.Written.Imports.Select(static import => import.Path).Where(IsOwn).Select(written => file.Expand(written, properties)).Where(file.Paths.IsOpen),
    ];

    private static string? Nearest(string directory, string name)
    {
        for (var folder = directory; folder is { Length: > 0 }; folder = Path.GetDirectoryName(folder))
        {
            if (Path.Combine(folder, name) is var shared && File.Exists(shared))
                return shared;
        }

        return null;
    }

    private static bool IsOwn(string import) =>
        !IsSharedAbove(import) && !Array.Exists(ShippedFolders, folder => import.Contains(folder, StringComparison.OrdinalIgnoreCase));

    private static bool IsSharedAbove(string import) =>
        import.Contains("OfFileAbove", StringComparison.OrdinalIgnoreCase) && Array.Exists(SharedNames, name => import.Contains(name, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<WrittenImport> Imported(HeldFile file, KnownProperties properties) => file.Written.Imports
        .SelectMany(import => Followed(file, import.Path, properties).Select(path => new WrittenImport(path, import.IsFixed && file.IsFixed)));

    private static IEnumerable<string> Followed(HeldFile file, string written, KnownProperties properties)
    {
        if (!IsSharedAbove(written))
            return file.Paths.Imports(file.Expand(written, properties));

        var above = Path.GetDirectoryName(Path.GetDirectoryName(file.Paths.HoldingFile)) ?? string.Empty;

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
            return new([], [], []) { IsUnread = true };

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

            return new(
                [.. Values(document, "Compile", "Include").Select(static import => import.Path)],
                [.. Values(document, "Import", "Project")],
                WrittenProperty.In(document));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    private static IEnumerable<WrittenImport> Values(XDocument document, string element, string attribute) => document.Descendants()
        .Where(node => string.Equals(node.Name.LocalName, element, StringComparison.Ordinal))
        .SelectMany(node => (node.Attribute(attribute)?.Value ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => new WrittenImport(value, WrittenProperty.Holds(node, string.Empty))));

    private readonly record struct WrittenImport(string Path, bool IsFixed);

    private readonly record struct WrittenItems(string[] Sources, WrittenImport[] Imports, WrittenProperty[] Properties)
    {
        public bool IsUnread { get; init; }
    }

    private readonly record struct HeldFile(ItemPaths Paths, WrittenItems Written, bool IsFixed)
    {
        public IEnumerable<WrittenProperty> Properties
        {
            get
            {
                var (paths, isFixed) = (Paths, IsFixed);

                return Written.Properties.Select(property => property with { Value = paths.Expanded(property.Value), IsFixed = property.IsFixed && isFixed });
            }
        }

        public IEnumerable<string> Probed(KnownProperties properties)
        {
            var (file, paths) = (this, Paths);

            return Written.Sources.SelectMany(source => file.Sources(source, properties)).Select(paths.SourcePath)
                .Concat(Written.Imports.Where(static import => !IsSharedAbove(import.Path)).Select(import => paths.ImportPath(file.Expand(import.Path, properties))))
                .OfType<string>()
                .Append(paths.HoldingFile);
        }

        public string Expand(string written, KnownProperties properties) => properties.Expand(Paths.Expanded(written));

        public string[] Sources(string written, KnownProperties properties) =>
            Expand(written, properties).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private readonly record struct Remembered(DateTime Stamp, WrittenItems Items);
}
