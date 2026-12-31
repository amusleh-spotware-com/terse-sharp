using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public static class PositionFormat
{
    public static string Describe(Location location)
    {
        var span = Source(location);

        return Describe(span.Path, span.StartLinePosition);
    }

    public static string Describe(string root, Location location)
    {
        var span = Source(location);

        return Describe(Relative(root, span.Path), span.StartLinePosition);
    }

    public static string Describe(string path, LinePosition position) =>
        string.Create(CultureInfo.InvariantCulture, $"{path}:{position.Line + 1}:{position.Character + 1}");

    public static string Relative(string root, string? path)
    {
        if (path is not { Length: > 0 } file)
            return "-";

        var source = RazorFiles.IsGenerated(file) ? RazorGeneratedMap.Describe(file) : file;

        return PathBoundary.Contains(root, source) ? Path.GetRelativePath(root, source) : source;
    }

    public static FileLinePositionSpan Source(Location location)
    {
        var mapped = location.GetMappedLineSpan();

        if (mapped.HasMappedPath)
            return mapped;

        return location.SourceTree is { } tree && RazorFiles.IsGenerated(tree.FilePath)
            ? new FileLinePositionSpan(RazorGeneratedMap.SourceOf(tree.FilePath) ?? tree.FilePath, LinePosition.Zero, LinePosition.Zero)
            : location.GetLineSpan();
    }

    public static string Range(Location location)
    {
        var span = Source(location);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{span.Path}:{span.StartLinePosition.Line + 1}-{span.EndLinePosition.Line + 1}");
    }

    private static bool IsUnmappedRazor(Location location) =>
        RazorFiles.IsGenerated(location.SourceTree?.FilePath) && !location.GetMappedLineSpan().HasMappedPath;

    private static Location Written(SyntaxNode node) =>
        node is Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax property && IsUnmappedRazor(node.GetLocation())
            ? property.Identifier.GetLocation()
            : node.GetLocation();

    public static string LineRange(SyntaxNode node)
    {
        var location = Written(node);

        if (IsUnmappedRazor(location))
            return "generated";

        var span = Source(location);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{span.StartLinePosition.Line + 1}-{span.EndLinePosition.Line + 1}");
    }
}
