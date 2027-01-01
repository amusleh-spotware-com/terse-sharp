using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public static class DeclaredParts
{
    public static ImmutableArray<SyntaxReference> InOrder(ISymbol symbol)
    {
        var parts = RazorGeneratedMap.Known(symbol).DeclaringSyntaxReferences;

        return symbol is INamedTypeSymbol && parts.Length > 1
            ? [.. parts
                .OrderBy(static part => !IsRazor(part.SyntaxTree))
                .ThenBy(static part => GeneratedCode.IsGeneratedName(part.SyntaxTree.FilePath))
                .ThenBy(static part => part.SyntaxTree.FilePath, StringComparer.Ordinal)
                .ThenBy(static part => part.Span.Start)]
            : parts;
    }

    public static SourceParts Split(string root, ISymbol symbol)
    {
        var parts = InOrder(symbol);
        var written = parts.RemoveAll(part => IsEmitted(root, part));

        return written.IsEmpty ? new(parts, []) : new(written, parts.RemoveAll(part => !IsEmitted(root, part)));
    }

    public static string Unshown(string root, SyntaxReference part)
    {
        var place = Location.Create(part.SyntaxTree, part.Span);
        var span = place.GetLineSpan();

        return string.Create(CultureInfo.InvariantCulture, $"{Label(root, place)}  generated, {span.EndLinePosition.Line - span.StartLinePosition.Line + 1} line(s) not shown");
    }

    public static Location? Place(ISymbol symbol)
    {
        var locations = RazorGeneratedMap.Known(symbol).Locations;

        return locations.FirstOrDefault(static location => location.SourceTree is { } tree && IsRazor(tree))
            ?? locations.FirstOrDefault(static location => location.IsInSource);
    }

    public static string Label(string root, Location location)
    {
        var isRazor = location.SourceTree is { } tree && IsRazor(tree);
        var span = isRazor ? PositionFormat.Source(location) : location.GetLineSpan();
        var path = PositionFormat.Relative(root, span.Path);

        return isRazor && !IsWritten(location)
            ? path
            : string.Create(CultureInfo.InvariantCulture, $"{path}:{span.StartLinePosition.Line + 1}-{span.EndLinePosition.Line + 1}");
    }

    private static bool IsWritten(Location location) =>
        location.GetMappedLineSpan().HasMappedPath
        && location.SourceTree?.GetMappedLineSpan(new TextSpan(location.SourceSpan.End, 0)).HasMappedPath is true;

    private static bool IsRazor(SyntaxTree tree) => RazorFiles.IsGenerated(tree.FilePath);

    private static bool IsEmitted(string root, SyntaxReference part) =>
        !IsRazor(part.SyntaxTree) && GeneratedCode.IsGenerated(root, part.SyntaxTree.FilePath);
}

public readonly record struct SourceParts(ImmutableArray<SyntaxReference> Shown, ImmutableArray<SyntaxReference> Named);
