using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace TerseSharp.Core;

public readonly record struct ProjectSnapshot(string ProjectPath, byte[] Bytes, IReadOnlyList<string> AddedFiles, bool Synced = false);

public static class ProjectFileGuard
{
    public static async Task<ProjectSnapshot?> CaptureAsync(
        string? projectPath,
        IReadOnlyList<string> addedFiles,
        CancellationToken cancellationToken)
    {
        if (projectPath is not { Length: > 0 } path || addedFiles.Count is 0 || !File.Exists(path))
            return null;

        if (!Globs(path))
            return null;

        return new ProjectSnapshot(path, await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false), addedFiles);
    }

    private static bool Globs(string path) => ProjectGlobs.Memoized(path);

    public static async Task<bool> RestoreAsync(ProjectSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (!File.Exists(snapshot.ProjectPath))
            return true;

        var current = await File.ReadAllBytesAsync(snapshot.ProjectPath, cancellationToken).ConfigureAwait(false);

        if (current.AsSpan().SequenceEqual(snapshot.Bytes))
            return true;

        return Settled(snapshot, current) is { } settled
            ? await TryWriteAsync(snapshot.ProjectPath, settled, cancellationToken).ConfigureAwait(false)
            : AddedItems(Text(current), snapshot) <= AddedItems(Text(snapshot.Bytes), snapshot);
    }

    public static async Task<FileStamp?> RestoredStampAsync(ProjectSnapshot snapshot, CancellationToken cancellationToken)
    {
        try
        {
            var stamp = FileStamp.Of(snapshot.ProjectPath);
            var current = await File.ReadAllBytesAsync(snapshot.ProjectPath, cancellationToken).ConfigureAwait(false);

            return current.AsSpan().SequenceEqual(snapshot.Bytes) ? stamp : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string Unrestored(string root, IEnumerable<ProjectSnapshot> snapshots) => string.Concat(snapshots.Select(snapshot => string.Create(
        CultureInfo.InvariantCulture,
        $"\nWARNING {PositionFormat.Relative(root, snapshot.ProjectPath).Replace('\\', '/')} still lists the new file(s) as explicit items, so the next build answers NETSDK1022; remedy: delete only these with edit_text, and keep the rest of the file: {string.Join(' ', IncludesOf(snapshot).Select(static include => "<Compile Include=\"" + include + "\" />"))}")));

    private static IEnumerable<string> IncludesOf(ProjectSnapshot snapshot) =>
        snapshot.AddedFiles.Select(file => Path.GetRelativePath(Path.GetDirectoryName(snapshot.ProjectPath) ?? string.Empty, file).Replace('/', '\\'));

    private static int AddedItems(string text, ProjectSnapshot snapshot) =>
        Parsed(text) is { } root ? root.Descendants().Count(element => IsAddedItem(element, snapshot.AddedFiles)) : 0;

    internal static bool OnlyRedundantCompileItems(string before, string after, IReadOnlyList<string> addedFiles)
    {
        if (Parsed(before) is not { } original || Parsed(after) is not { } rewritten)
            return false;

        Strip(original, addedFiles);
        Strip(rewritten, addedFiles);

        return XNode.DeepEquals(original, rewritten);
    }

    private static XElement? Parsed(string text)
    {
        try
        {
            if (XDocument.Parse(text).Root is not { } root)
                return null;

            Condense(root);

            return root;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static void Condense(XElement element)
    {
        foreach (var node in element.Nodes().OfType<XText>().Where(IsBlank).ToArray())
            node.Remove();

        foreach (var child in element.Elements())
            Condense(child);
    }

    private static bool IsBlank(XText node) => node.Value.AsSpan().IsWhiteSpace();

    private static void Strip(XElement root, IReadOnlyList<string> addedFiles)
    {
        foreach (var item in root.Descendants().Where(element => IsAddedItem(element, addedFiles)).ToArray())
            item.Remove();

        foreach (var group in root.Elements().Where(IsEmptyItemGroup).ToArray())
            group.Remove();
    }

    private static bool IsAddedItem(XElement element, IReadOnlyList<string> addedFiles)
    {
        if (element.Name.LocalName is not "Compile" || element.HasElements)
            return false;

        if (element.Attribute("Include") is not { NextAttribute: null, PreviousAttribute: null } include)
            return false;

        var name = FileName(include.Value);

        foreach (var file in addedFiles)
        {
            if (name.Equals(FileName(file), StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes).TrimStart('﻿');

    private static byte[]? Settled(ProjectSnapshot snapshot, byte[] current)
    {
        var before = Text(snapshot.Bytes);
        var after = Encoding.UTF8.GetString(current);

        return OnlyRedundantCompileItems(before, Text(current), snapshot.AddedFiles) switch
        {
            true => snapshot.Bytes,
            _ when Encoding.UTF8.GetBytes(after).AsSpan().SequenceEqual(current) => WithoutAddedItems(before, after, snapshot),
            _ => null,
        };
    }

    private static byte[]? WithoutAddedItems(string before, string after, ProjectSnapshot snapshot)
    {
        var directory = Path.GetDirectoryName(snapshot.ProjectPath) ?? string.Empty;
        var kept = after;

        foreach (var file in snapshot.AddedFiles)
        {
            var item = AddedItem(Path.GetRelativePath(directory, file));

            if (!item.IsMatch(before))
                kept = item.Replace(kept, string.Empty);
        }

        return kept.Length == after.Length ? null : Encoding.UTF8.GetBytes(kept);
    }

    private static Regex AddedItem(string relative)
    {
        var include = Regex.Escape(relative.Replace('\\', '/')).Replace("/", @"[\\/]", StringComparison.Ordinal);

        return new Regex(
            "[ \\t]*<Compile Include=\"" + include + "\"\\s*/>[ \\t]*(?:\\r?\\n)?",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    }

    private static async Task<bool> TryWriteAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        try
        {
            await AtomicWrite.BytesAsync(path, content, cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (Exception replaced) when (replaced is IOException or UnauthorizedAccessException)
        {
            return await TryOverwriteAsync(path, content, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<bool> TryOverwriteAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        try
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous);

            await using (stream.ConfigureAwait(false))
            {
                await stream.WriteAsync(content, cancellationToken).ConfigureAwait(false);
                stream.SetLength(content.Length);
            }

            return true;
        }
        catch (Exception denied) when (denied is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsEmptyItemGroup(XElement element) =>
        element is { Name.LocalName: "ItemGroup", HasAttributes: false } && !element.Nodes().Any();

    private static ReadOnlySpan<char> FileName(ReadOnlySpan<char> path) => path[(path.LastIndexOfAny('/', '\\') + 1)..];
}
