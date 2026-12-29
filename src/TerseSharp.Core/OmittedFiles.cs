using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal readonly record struct OmittedScope(LoadedWorkspace Workspace, Solution Edited, InactiveReach Reach);

internal readonly record struct OmittedLines(NamedLine[] Lines, bool Unchecked);

internal static class OmittedFiles
{
    private const string Unread = "NOTE files that a project links through a property were not checked: MSBuild took over 5 s or did not evaluate; ask again to go on";

    private const string Where = "in a file no loaded project compiles";
    private const string Remedy = "if its project leaves the file out by a condition, load_workspace configuration= or targetFramework= loads the build that compiles it";

    public static async Task<string?> LookupNoteAsync(OmittedScope scope, CancellationToken cancellationToken) =>
        Noted(await FindAsync(scope, cancellationToken).ConfigureAwait(false), "HEURISTIC ", " - not searched; " + Remedy);

    public static async Task<string?> EditNoteAsync(OmittedScope scope, CancellationToken cancellationToken) =>
        Noted(await FindAsync(scope, cancellationToken).ConfigureAwait(false), "WARNING ", " - this edit does not change them, so a build that compiles them can fail; edit them by hand, or " + Remedy);

    private static string? Noted(OmittedLines found, string tag, string advice) => NamedLines.Joined(
        found.Lines is [] ? null : tag + NamedLines.Described(found.Lines, Where) + advice,
        found.Unchecked ? Unread : null);

    private static async Task<OmittedLines> FindAsync(OmittedScope scope, CancellationToken cancellationToken)
    {
        if (scope.Reach.IsEmpty || scope.Reach.Confined)
            return new([], false);

        var candidates = await OmittedCandidates.OfAsync(scope, cancellationToken).ConfigureAwait(false);
        ConcurrentBag<NamedLine> found = [];

        await Parallel.ForEachAsync(
            candidates.Paths,
            ParallelWork.Options(cancellationToken),
            async (path, token) =>
            {
                foreach (var name in await NamesAsync(path, scope.Reach, token).ConfigureAwait(false))
                    found.Add(new(PositionFormat.Relative(scope.Workspace.Root, path), name.Line, name.Name));
            }).ConfigureAwait(false);

        return new(
            [
                .. found
                    .OrderBy(static line => NamelessUses.IsNameless(line.Name))
                    .DistinctBy(static line => (line.Path, line.Line))
                    .OrderBy(static line => line.Path, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(static line => line.Line),
            ],
            candidates.Unchecked);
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
