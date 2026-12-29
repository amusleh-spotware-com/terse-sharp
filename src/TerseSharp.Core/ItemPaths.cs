using System.Buffers;

namespace TerseSharp.Core;

internal readonly record struct ItemPaths(string HoldingFile, string ProjectDirectory)
{
    private const int DriveLength = 2;
    private static readonly SearchValues<char> Wildcards = SearchValues.Create("*?");

    private string HoldingDirectory => Path.GetDirectoryName(HoldingFile) ?? string.Empty;

    public IEnumerable<string> Sources(string written) => Resolved(written, ProjectDirectory);

    public IEnumerable<string> Imports(string written) => Resolved(written, HoldingDirectory);

    public bool IsOpen(string written) => IsUnresolved(Expanded(written));

    private IEnumerable<string> Resolved(string written, string from)
    {
        var value = Expanded(written);

        if (IsUnresolved(value))
            return [];

        var full = Path.GetFullPath(Path.Combine(from, value.Replace('\\', Path.DirectorySeparatorChar)));

        return full.AsSpan().ContainsAny(Wildcards) ? Matching(full.Replace('\\', '/')) : Existing(full);
    }

    private string Expanded(string written) => written
        .Replace("$(MSBuildThisFileDirectory)", HoldingDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
        .Replace("$(MSBuildProjectDirectory)", ProjectDirectory, StringComparison.OrdinalIgnoreCase)
        .Replace("$(ProjectDir)", ProjectDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool IsUnresolved(string value) =>
        value.Contains("$(", StringComparison.Ordinal) || value.Contains("@(", StringComparison.Ordinal) || value.Contains('%', StringComparison.Ordinal);

    private static string[] Existing(string file) => File.Exists(file) ? [file] : [];

    private static IEnumerable<string> Matching(string glob)
    {
        var reach = GlobReach.From(glob);
        var pattern = FileGlob.Compile(glob);

        return reach.Folder.Length <= DriveLength
            ? []
            : WorkspaceFiles.Within(reach.Folder, reach.Depth, asked: true).Where(file => pattern.Matches(file)).Select(static file => Path.GetFullPath(file));
    }
}
