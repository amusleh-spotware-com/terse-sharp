using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal readonly record struct OmittedScope(LoadedWorkspace Workspace, Solution Edited, InactiveReach Reach);

internal static class OmittedFiles
{
    private const string Where = "in a file no loaded project compiles";
    private const string Remedy = "if its project leaves the file out by a condition, load_workspace configuration= or targetFramework= loads the build that compiles it";

    public static async Task<string?> LookupNoteAsync(OmittedScope scope, CancellationToken cancellationToken) =>
        await FindAsync(scope, cancellationToken).ConfigureAwait(false) is { Length: > 0 } lines
            ? "HEURISTIC " + NamedLines.Described(lines, Where) + " - not searched; " + Remedy
            : null;

    public static async Task<string?> EditNoteAsync(OmittedScope scope, CancellationToken cancellationToken) =>
        await FindAsync(scope, cancellationToken).ConfigureAwait(false) is { Length: > 0 } lines
            ? "WARNING " + NamedLines.Described(lines, Where) + " - this edit does not change them, so a build that compiles them can fail; edit them by hand, or " + Remedy
            : null;

    private static async Task<NamedLine[]> FindAsync(OmittedScope scope, CancellationToken cancellationToken)
    {
        if (scope.Reach.IsEmpty || scope.Reach.Confined)
            return [];

        ConcurrentBag<NamedLine> found = [];

        await Parallel.ForEachAsync(
            await OmittedCandidates.OfAsync(scope, cancellationToken).ConfigureAwait(false),
            ParallelWork.Options(cancellationToken),
            async (path, token) =>
            {
                foreach (var name in await NamesAsync(path, scope.Reach, token).ConfigureAwait(false))
                    found.Add(new(PositionFormat.Relative(scope.Workspace.Root, path), name.Line, name.Name));
            }).ConfigureAwait(false);

        return
        [
            .. found
                .OrderBy(static line => NamelessUses.IsNameless(line.Name))
                .DistinctBy(static line => (line.Path, line.Line))
                .OrderBy(static line => line.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(static line => line.Line),
        ];
    }

    private static async Task<InactiveName[]> NamesAsync(string path, InactiveReach reach, CancellationToken cancellationToken)
    {
        try
        {
            var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);

            return reach.MayHold(text)
                ? Array.FindAll(Named(await CSharpSyntaxTree.ParseText(text, path: path, cancellationToken: cancellationToken).GetRootAsync(cancellationToken).ConfigureAwait(false)), reach.Holds)
                : [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static InactiveName[] Named(SyntaxNode root)
    {
        var lines = root.SyntaxTree.GetText().Lines;

        return
        [
            .. root.DescendantTokens()
                .Where(static token => token.IsKind(SyntaxKind.IdentifierToken))
                .Select(token => new InactiveName(token.ValueText, token.SpanStart, lines.GetLineFromPosition(token.SpanStart).LineNumber + 1)),
            .. InactiveIndex.Names(root),
            .. NamelessUses.Every(root),
        ];
    }
}
