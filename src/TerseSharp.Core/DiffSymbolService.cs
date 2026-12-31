using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public static class DiffSymbolService
{
    public static async Task<Result<string>> MapAsync(
        LoadedWorkspace workspace,
        IReadOnlyList<DiffHunk> hunks,
        DiffMapping mapping,
        CancellationToken cancellationToken)
    {
        if (OutlineService.Rejected(mapping.Ids) is { } refusal)
            return refusal;

        var solution = workspace.Solution;

        if (DiffSymbolMemo.Find(hunks, solution, mapping) is { } known)
            return Result.Ok(known);

        var records = new List<DiffRecord>(Math.Min(Math.Max(hunks.Count, 1), 512));
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var group in hunks.GroupBy(hunk => hunk.Path, StringComparer.Ordinal))
            await AppendFileAsync(workspace, group.Key, group, records, seen, mapping.Ids, cancellationToken).ConfigureAwait(false);

        var shown = records.GetRange(0, ResultCap.Shown(records.Count, mapping.MaxResults));
        var lines = await DiffRecord.RenderedAsync(workspace, shown, mapping.Ids, cancellationToken).ConfigureAwait(false);

        var answer = Rendered(lines, records.Count, hunks.Count);

        return Result.Ok(ReferenceEquals(workspace.Solution, solution) ? DiffSymbolMemo.Kept(hunks, solution, mapping, answer) : answer);
    }

    private static string Rendered(string[] lines, int total, int hunks)
    {
        var response = new ResponseBuilder("diff_symbols", string.Empty);

        response.Summary(lines.Length, total, "declarations", "path= or maxResults=");

        if (hunks is 0)
            response.Note("the diff carried no hunks; nothing changed in the compared range");

        Steer(response, lines);

        foreach (var line in lines)
            response.Line(line);

        return response.ToString();
    }

    private static async Task AppendFileAsync(
        LoadedWorkspace workspace,
        string path,
        IEnumerable<DiffHunk> hunks,
        List<DiffRecord> records,
        HashSet<string> seen,
        string ids,
        CancellationToken cancellationToken)
    {
        var document = SourceFile.IsCSharp(path) ? DocumentLookup.Find(workspace, path) : null;

        if (document is null)
        {
            Add(records, seen, Unmapped(path, hunks));

            return;
        }

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var isWritten = IsWritten(document, root, ids);
        var model = isWritten && root is not null ? WrittenReference.ModelOf(root.SyntaxTree) : await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var folded = new List<Folded>();

        foreach (var hunk in hunks)
            Place(folded, records, seen, Declared(root, model, text, path, hunk, cancellationToken), hunk, isWritten);

        foreach (var entry in folded)
            records.Add(new DiffRecord(string.Create(CultureInfo.InvariantCulture, $"{path}:{string.Join(',', entry.Ranges)}"), entry.Symbol) { Written = isWritten ? document : null });
    }

    private static bool IsWritten(Document document, SyntaxNode? root, string ids) => ids is "short"
        && !document.Project.TryGetCompilation(out _)
        && root is CompilationUnitSyntax unit
        && !unit.Members.Any(static member => member is GlobalStatementSyntax or IncompleteMemberSyntax);

    private static void Add(List<DiffRecord> records, HashSet<string> seen, string record)
    {
        if (seen.Add(record))
            records.Add(new DiffRecord(record, null));
    }

    private static Mapped Declared(
        SyntaxNode? root,
        SemanticModel? model,
        SourceText text,
        string path,
        DiffHunk hunk,
        CancellationToken cancellationToken)
    {
        if (root is null || model is null || HunkSpan.Covering(text, hunk) is not { } span)
            return new Mapped(null, Raw(path, hunk, "the hunk covers no line of the current file"));

        var innermost = root.FindNode(span, getInnermostNodeForTie: true);
        var containing = innermost.AncestorsAndSelf().OfType<MemberDeclarationSyntax>().FirstOrDefault();

        if (containing is null)
            return new Mapped(null, Raw(path, hunk, "the hunk spans no single declaration"));

        var declared = containing is BaseFieldDeclarationSyntax { Declaration.Variables: var variables }
            ? variables is [var only] ? only : innermost.AncestorsAndSelf().OfType<VariableDeclaratorSyntax>().FirstOrDefault() ?? (SyntaxNode)containing
            : containing;
        var symbol = model.GetDeclaredSymbol(declared, cancellationToken);

        return symbol is null
            ? new Mapped(null, Raw(path, hunk, "the declaration has no symbol"))
            : new Mapped(symbol, null);
    }

    private static string Raw(string path, DiffHunk hunk, string reason) => string.Create(
        CultureInfo.InvariantCulture,
        $"{path}:{hunk.Start}-{hunk.End}  HEURISTIC {reason}");

    private const int MaxSteeredPaths = 3;

    private static void Steer(ResponseBuilder response, string[] lines)
    {
        var unmapped = lines
            .Where(record => record.Contains("  HEURISTIC ", StringComparison.Ordinal))
            .Select(Addressed)
            .Distinct(StringComparer.Ordinal)
            .Take(MaxSteeredPaths)
            .ToArray();

        if (unmapped.Length is 0)
            return;

        response.Note("for the hunk text these could not map, call " + string.Join(" then ", unmapped.Select(path => "diff_text path=" + path)));
    }

    private static void Place(List<Folded> folded, List<DiffRecord> records, HashSet<string> seen, Mapped mapped, DiffHunk hunk, bool isWritten)
    {
        if (mapped.Symbol is not { } symbol)
        {
            Add(records, seen, mapped.Raw ?? string.Empty);

            return;
        }

        var id = isWritten ? WrittenReference.IdentityOf(symbol) : SymbolId.From(symbol).Value;
        var range = string.Create(CultureInfo.InvariantCulture, $"{hunk.Start}-{hunk.End}");

        if (folded.Find(entry => string.Equals(entry.Id, id, StringComparison.Ordinal)).Ranges is { } ranges)
            ranges.Add(range);
        else
            folded.Add(new Folded(id, symbol, [range]));
    }

    private readonly record struct Mapped(ISymbol? Symbol, string? Raw);

    private readonly record struct Folded(string Id, ISymbol Symbol, List<string> Ranges);

    private static string Unmapped(string path, IEnumerable<DiffHunk> hunks)
    {
        var count = hunks.Count();

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{path}  {count} hunk{(count is 1 ? string.Empty : "s")}  HEURISTIC not a C# document in this workspace");
    }

    internal static string Addressed(string record)
    {
        var marker = record.IndexOf("  ", StringComparison.Ordinal);
        var head = marker > 0 ? record.AsSpan(0, marker) : record.AsSpan();
        var range = head.LastIndexOf(':');

        return new string(range > 0 ? head[..range] : head);
    }
}
