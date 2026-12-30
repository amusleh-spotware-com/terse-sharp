using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal readonly record struct OmittedScope(LoadedWorkspace Workspace, Solution Edited, InactiveReach Reach)
{
    public TimeSpan Budget { get; init; } = ConfigurationBuilds.Budget;
}

internal readonly record struct OmittedLines(NamedLine[] Lines, NamedLine[] Fresh, string? Gaps);

internal static class OmittedFiles
{
    private const string Unread = "NOTE files that a project links through a property were not checked: MSBuild took over 5 s or did not evaluate; ask again to go on";

    private const string Where = "in a file no loaded project compiles";
    private const string Later = "in a file written after this load";
    private const string Soon = " - not read yet, the next call reads it";
    private const string Remedy = "if its project leaves the file out by a condition, load_workspace configuration= or targetFramework= loads the build that compiles it";

    public static async Task<string?> LookupNoteAsync(OmittedScope scope, CancellationToken cancellationToken) =>
        Noted(await FindAsync(scope, cancellationToken).ConfigureAwait(false), "HEURISTIC ", " - not searched; " + Remedy);

    public static async Task<string?> EditNoteAsync(OmittedScope scope, CancellationToken cancellationToken) =>
        Noted(await FindAsync(scope, cancellationToken).ConfigureAwait(false), "WARNING ", " - this edit does not change them, so a build that compiles them can fail; edit them by hand, or " + Remedy);

    private static string? Noted(OmittedLines found, string tag, string advice) => NamedLines.Joined(
        NamedLines.Joined(Listed(found.Lines, tag, Where, advice), Listed(found.Fresh, tag, Later, Soon)),
        found.Gaps);

    private static string? Listed(NamedLine[] lines, string tag, string where, string advice) =>
        lines is [] ? null : tag + NamedLines.Described(lines, where) + advice;

    private static string? Gaps(OmittedScope scope, OmittedPaths candidates) => NamedLines.Joined(
        candidates.Unread is [] ? null : "NOTE files that " + string.Join(", ", candidates.Unread.Select(file => PositionFormat.Relative(scope.Workspace.Root, file))) + " links were not checked: it did not open or parse",
        candidates.Unchecked ? Unread : null);

    private static async Task<OmittedLines> FindAsync(OmittedScope scope, CancellationToken cancellationToken)
    {
        if (scope.Reach.IsEmpty || scope.Reach.Confined)
            return new([], [], null);

        var candidates = await OmittedCandidates.OfAsync(scope, cancellationToken).ConfigureAwait(false);
        ConcurrentBag<NamedLine> found = [];
        ConcurrentBag<NamedLine> fresh = [];

        var naming = await scope.Workspace.Indexes.Words.Loose.NamingAsync(candidates.Paths, scope.Reach.Wanted, cancellationToken).ConfigureAwait(false);

        await Parallel.ForEachAsync(
            naming,
            ParallelWork.Options(cancellationToken),
            async (path, token) =>
            {
                if (await NamesAsync(path, scope.Reach, token).ConfigureAwait(false) is not { Length: > 0 } names)
                    return;

                var target = scope.Workspace.Sync.NoticeFresh(path) ? fresh : found;

                foreach (var name in names)
                    target.Add(new(PositionFormat.Relative(scope.Workspace.Root, path), name.Line, name.Name));
            }).ConfigureAwait(false);

        return new(Ordered(found), Ordered(fresh), Gaps(scope, candidates));
    }

    private static NamedLine[] Ordered(ConcurrentBag<NamedLine> found) =>
    [
        .. found
            .OrderBy(static line => NamelessUses.IsNameless(line.Name))
            .DistinctBy(static line => (line.Path, line.Line))
            .OrderBy(static line => line.Path, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static line => line.Line),
    ];

    private static async Task<InactiveName[]> NamesAsync(string path, InactiveReach reach, CancellationToken cancellationToken)
    {
        try
        {
            var text = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);

            return Array.FindAll(Named(await CSharpSyntaxTree.ParseText(text, path: path, cancellationToken: cancellationToken).GetRootAsync(cancellationToken).ConfigureAwait(false)), reach.Holds);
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
