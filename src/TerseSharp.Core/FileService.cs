using System.Buffers;
using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public static partial class FileService
{
    public const string UnforcedRefusal = "C# file(s) no project compiles yet are written only with force: ";

    public static bool IsUnforced(TerseError error) =>
        error.Code is TerseErrorCode.InvalidArgument && error.Message.StartsWith(UnforcedRefusal, StringComparison.Ordinal);

    private const string CondensedMarker = "condensed=true - blank lines dropped; verbose=true keeps them";
    private const int GutterStride = 10;
    public const int MaxResponseCharacters = 46 * 1024;

    public const int DefaultResponseCharacters = 40 * 1024;

    private const int MaxNearMisses = 3;

    public static async Task<Result<string>> ReadTextAsync(
    LoadedWorkspace workspace,
    string path,
    ReadRequest request,
    CancellationToken cancellationToken)
    {
        var resolved = Readable(workspace, path);

        if (!resolved.IsOk)
            return Result.Fail<string>(resolved.Error!);

        var full = resolved.Value!;
        var label = PathBoundary.Contains(workspace.Root, full) ? path : Outside(full);

        return File.Exists(full)
            ? await PresentFileAsync(full, label, request, cancellationToken).ConfigureAwait(false)
            : Result.Fail<string>(await MissingDocument.ReadAsync(workspace, label, cancellationToken).ConfigureAwait(false));
    }

    public static Task<Result<string>> WriteTextAsync(
            LoadedWorkspace workspace,
            string path,
            string content,
            bool dryRun,
            bool force,
            bool allowErrors,
            bool verbose,
            bool allowPolicy,
            bool overwrite,
            CancellationToken cancellationToken) =>
        TextWrittenAsync(workspace, path, content, new(dryRun, force, allowErrors, verbose, allowPolicy, overwrite, Restored: false), cancellationToken);

    public static Task<Result<string>> RestoreTextAsync(
            LoadedWorkspace workspace,
            string path,
            string content,
            bool dryRun,
            bool force,
            bool allowErrors,
            bool verbose,
            bool allowPolicy,
            CancellationToken cancellationToken) =>
        TextWrittenAsync(workspace, path, content, new(dryRun, force, allowErrors, verbose, allowPolicy, Overwrite: true, Restored: true), cancellationToken);

    private static async Task<Result<string>> TextWrittenAsync(LoadedWorkspace workspace, string path, string content, TextWrite write, CancellationToken cancellationToken)
    {
        var resolved = Writable(workspace, path, write.Force);

        if (!resolved.IsOk)
            return Result.Fail<string>(resolved.Error!);

        var full = resolved.Value!;

        if (SourceFile.Reject(workspace, path, full, write.Force) is { } refusal)
            return refusal;

        return workspace.Contains(full)
            ? await InsideAsync(workspace, path, full, content, write, cancellationToken).ConfigureAwait(false)
            : await OutsideWriteAsync(workspace, full, content, write, cancellationToken).ConfigureAwait(false);
    }

    private readonly record struct TextWrite(bool DryRun, bool Force, bool AllowErrors, bool Verbose, bool AllowPolicy, bool Overwrite, bool Restored);

    public static async Task<Result<string>> EditTextAsync(
        LoadedWorkspace workspace,
        string path,
        EditRequest request,
        CancellationToken cancellationToken)
    {
        var resolved = Writable(workspace, path, request.Force);

        if (!resolved.IsOk)
            return Result.Fail<string>(resolved.Error!);

        var full = resolved.Value!;

        if (SourceFile.Reject(workspace, path, full, request.Force) is { } refusal)
            return refusal;

        if (!File.Exists(full))
            return Result.Fail<string>(Errors.DocumentNotFound(path));

        var before = await EncodedFile.TextAsync(full, cancellationToken).ConfigureAwait(false);
        var notes = new List<string>();
        var rewritten = ElidedSearch.Stub(before, ElidedSearch.Literal(path) ? request.OldText : null, request.Occurrence) is { } stub
            ? Result.Fail<string>(stub)
            : Rewrite(before, request, notes);

        return rewritten.IsOk
            ? await ApplyAsync(workspace, full, path, before, await ImportedAsync(workspace, path, rewritten.Value!, request, cancellationToken).ConfigureAwait(false), request, notes, cancellationToken).ConfigureAwait(false)
            : Result.Fail<string>(rewritten.Error!);
    }

    private static Result<string> Rewrite(string before, EditRequest requested, List<string> notes)
    {
        var request = requested with { OldText = WithoutByteOrderMark(requested.OldText), NewText = WithoutByteOrderMark(requested.NewText) };

        if (Misplaced(request) is { } misplaced)
            return Result.Fail<string>(misplaced);

        if (request.Section is { Length: > 0 } section)
            return Section(before, section, request.NewText, request.Place, request.Occurrence);

        return request.ReplaceAll
            ? Every(before, request.OldText, request.NewText, notes)
            : Snippet(before, request.OldText, request.NewText, request.Occurrence, notes);
    }

    private static Result<string> Snippet(string before, string oldText, string newText, int occurrence, List<string> notes)
    {
        if (oldText.Length is 0)
            return Result.Fail<string>(Errors.Blank("oldText"));

        var match = Picked(before, oldText, occurrence);
        var selected = occurrence > 0 ? match.Start >= 0 : match.IsUnique;

        if (!selected)
            return Result.Fail<string>(NoMatch(before, oldText, match, occurrence));

        var ending = LineEndings.Dominant(before);
        var start = SplitCarriageReturn(before, match.Start) ? match.Start - 1 : match.Start;

        return Result.Ok(string.Concat(
            before.AsSpan(0, start),
            LineEndings.Adopt(Repositioned(before, newText, match, oldText, notes), ending),
            before.AsSpan(match.Start + match.Length)));
    }

    private const string ElisionNote = "NOTE the ... line in oldText stood for the lines between: ";

    private static string Elision(string before, SnippetMatch match)
    {
        var first = before.AsSpan(0, match.Start).Count('\n') + 1;
        var count = before.AsSpan(match.Start, match.Length).TrimEnd("\r\n").Count('\n') + 1;

        return string.Create(CultureInfo.InvariantCulture, $"{ElisionNote}{count} lines replaced, {first}-{first + count - 1}");
    }

    private static bool Quiet(IReadOnlyList<string>? notes) => notes is null || notes.All(note => note.StartsWith(ElisionNote, StringComparison.Ordinal));

    private static Result<string> Section(string before, string heading, string newText, string? place, int occurrence)
    {
        var located = DocumentOutline.Resolve(DocumentOutline.Headings(before), heading, occurrence, place is Append or Prepend);

        if (!located.IsOk)
            return Result.Fail<string>(located.Error!);

        var ending = LineEndings.Dominant(before);
        var lines = before.ReplaceLineEndings(ending).Split(ending);
        var target = located.Value;
        var (keep, resume) = Placed(lines, target.Section, target.Created is null ? place : Append);

        return Result.Ok(string.Join(ending, lines.Take(keep)
            .Concat(Inserted(LineEndings.Adopt(newText, ending).Split(ending), target.Created, place))
            .Concat(lines.Skip(resume))));
    }

    private static async Task<Result<string>> ApplyAsync(
        LoadedWorkspace workspace,
        string full,
        string path,
        string before,
        string after,
        EditRequest request,
        IReadOnlyList<string> notes,
        CancellationToken cancellationToken)
    {
        var pending = new List<PendingWrite>(1);

        Gateable(Pending(workspace, path, full, before, after), pending);

        if (await CompileGatedAsync(workspace, pending, request, cancellationToken).ConfigureAwait(false) is { } gated)
            return Annotated(gated, notes, before, after, request.Context);

        var policy = await PolicedAsync(workspace, [new PolicySource(full, before, after)], request.DryRun, request.AllowPolicy, cancellationToken).ConfigureAwait(false);

        if (!policy.IsOk)
            return Result.Fail<string>(policy.Error!);

        if (!request.DryRun && await StoredIfUnchangedAsync(workspace, full, before, after, cancellationToken).ConfigureAwait(false) is { } overtaken)
            return Result.Fail<string>(overtaken);

        return Result.Ok(Policed(policy.Value!, request.DryRun, DiffResponse("edit_text", path, before, after, request.DryRun, request.Verbose, workspace.Contains(full) ? null : full, notes, request.Context)));
    }

    private static Task StoredAsync(LoadedWorkspace workspace, string full, string content, bool inside, CancellationToken cancellationToken) =>
        inside ? WriteAsync(workspace, full, content, cancellationToken) : AtomicWrite.TextAsync(full, content, cancellationToken);

    internal static async Task<TerseError?> StoredIfUnchangedAsync(LoadedWorkspace workspace, string full, string before, string after, CancellationToken cancellationToken)
    {
        await using var held = await ProjectFileGate.EnterAsync([full], cancellationToken).ConfigureAwait(false);

        if (!string.Equals(await OnDiskAsync(full, cancellationToken).ConfigureAwait(false), before, StringComparison.Ordinal))
            return Errors.Overtaken([PositionFormat.Relative(workspace.Root, full)]);

        await StoredAsync(workspace, full, after, workspace.Contains(full), cancellationToken).ConfigureAwait(false);

        return null;
    }

    private static async Task<Result<PolicyVerdict>> PolicedAsync(LoadedWorkspace? workspace, IReadOnlyList<PolicySource> sources, bool dryRun, bool allowPolicy, CancellationToken cancellationToken)
    {
        var verdict = await TextPolicyGate.EvaluateAsync(workspace, sources, allowPolicy, cancellationToken).ConfigureAwait(false);

        return !dryRun && verdict.Blocks ? Result.Fail<PolicyVerdict>(Errors.PolicyViolation(verdict)) : Result.Ok(verdict);
    }

    private static string Policed(PolicyVerdict verdict, bool dryRun, string response) => verdict.Prefixed(dryRun, response);

    private static PolicySource[] Unpoliced(List<(string Path, Result<BatchEdit> Rewrite)> rewrites, List<PendingWrite> gated) =>
            [.. rewrites
            .Where(entry => entry.Rewrite.IsOk && !gated.Exists(write => string.Equals(write.Full, entry.Rewrite.Value.Write.Full, StringComparison.Ordinal)))
            .Select(entry => new PolicySource(entry.Rewrite.Value.Write.Full, entry.Rewrite.Value.Write.Before, entry.Rewrite.Value.Write.After))];

    private static async Task<string> OnDiskAsync(string full, CancellationToken cancellationToken) =>
        File.Exists(full) ? await EncodedFile.TextAsync(full, cancellationToken).ConfigureAwait(false) : string.Empty;

    private static bool Rewrites(PendingWrite entry, bool inside) => inside || !string.Equals(entry.Before, entry.After, StringComparison.Ordinal);

    private static TerseError NoMatch(string before, string oldText, SnippetMatch match, int occurrence)
    {
        if (occurrence > 0)
        {
            return Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"occurrence={occurrence} does not exist: oldText matched {match.Occurrences} times"),
                match.Occurrences is 0
                    ? "drop occurrence= and fix oldText first; " + Nearest(before, oldText)
                    : string.Create(CultureInfo.InvariantCulture, $"pass an occurrence between 1 and {match.Occurrences}"));
        }

        return match.Occurrences > 1
            ? Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"oldText matched {match.Occurrences} times{(match.Loose ? " ignoring indentation and blank lines" : string.Empty)}, expected exactly 1"),
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"pass occurrence=1..{match.Occurrences} to pick one, include more surrounding text so the match is unique, or pass section= for a markdown heading{Candidates(before, oldText, match)}"))
            : Errors.Invalid(
                "oldText matched 0 times, expected exactly 1 (line endings and whitespace were already normalized before this verdict)",
                TrailingBlanks.Remedy(before, oldText) ?? (MatchesDedented(before, oldText)
                    ? "it matches only once indentation and blank lines are ignored, but no one re-indentation offset fits every line - its lines drift to different depths - re-read the lines with read_text verbose=true and copy the anchor from there"
                    : Nearest(before, oldText)));
    }

    private static string Candidates(string before, string oldText, SnippetMatch match)
    {
        var sites = match.Elided ? ElidedSearch.Sites(before, oldText, MaxCandidateSites) : SnippetSearch.Sites(before, oldText, MaxCandidateSites);

        return sites.Count is 0 || (sites.Count < match.Occurrences && sites.Count < MaxCandidateSites)
            ? string.Empty
            : "\n" + string.Join("\n", sites);
    }

    private const int MaxCandidateSites = 5;

    private static string Nearest(string before, string oldText) => ElidedSearch.Halves(oldText) is not var (head, tail)
        ? Closest(before, oldText)
        : SnippetSearch.Find(before, head, 1) is { Occurrences: > 0, Start: var start }
            ? string.Create(CultureInfo.InvariantCulture, $"the text above the ... line is at line {before.AsSpan(0, start).Count('\n') + 1}, and no whole lines after it match the text below: {Closest(before, tail)}")
            : "the text above the ... line matches nothing: " + Closest(before, head);

    private static string Closest(string before, string oldText) =>
        SnippetSearch.NearestRegion(before, oldText) is { Length: > 0 } region
            ? region
            : SnippetSearch.NearMisses(before, oldText, MaxNearMisses) is { Count: > 0 } hits
                ? "the file's closest lines are - copy one verbatim from read_text: " + string.Join(" | ", hits)
                : "no line of the file resembles the first line of oldText; re-read the file with read_text, or pass section= for a markdown heading";

    private static async Task WriteAsync(LoadedWorkspace workspace, string full, string content, CancellationToken cancellationToken)
    {
        await AtomicWrite.TextAsync(full, content, cancellationToken).ConfigureAwait(false);
        workspace.Sync.Notice(full);
        workspace.Indexes.Noticed(full);
        await MarkupFork.AdoptAsync(workspace, full, content, cancellationToken).ConfigureAwait(false);
    }

    private static string DiffResponse(
        string tool,
        string path,
        string before,
        string after,
        bool dryRun,
        bool verbose,
        string? outside = null,
        IReadOnlyList<string>? notes = null,
        int context = 0)
    {
        var response = new ResponseBuilder(tool, dryRun ? "dryRun" : "applied").Verbose(verbose);
        var escaped = EscapedMarkup(path, after);
        var quiet = !dryRun && !verbose && !escaped && Quiet(notes);

        if (outside is { Length: > 0 })
            response.Note("outside-workspace  " + outside);

        foreach (var note in notes ?? [])
            response.Note(note);

        if (quiet && string.Equals(before, after, StringComparison.Ordinal))
            return Unchanged(response, path);

        return quiet && UnifiedDiff.ChangedLines(before, after) is var changed && changed > 0
            ? Condensed(response, path, changed, before, after, context)
            : Detailed(response, path, before, after, dryRun, verbose, escaped);
    }

    private static Result<string> Present(string path, string label, string text, ReadRequest request)
    {
        var answer = Rendered(path, label, text, request);

        return answer.IsOk ? Result.Ok(answer.Value! + Stamps(request) + SkillBudget.Stamp(path, request.Tokens, text)) : answer;
    }

    private static LineRange Tailed(string text, ReadRequest request)
    {
        if (request.Tail <= 0)
            return request.Range;

        var total = CountLines(text);

        return request.Range with { Start = Math.Max(1, total - request.Tail + 1), End = 0 };
    }

    private static Result<string> Outline(string path, string label, string text, ReadRequest request)
    {
        if (!DocumentOutline.IsMarkdown(path))
        {
            return Result.Fail<string>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'{label}' is not markdown, so it has no headings"),
                "drop headings=true, or use get_file_outline for a .cs file"));
        }

        var sections = DocumentOutline.Headings(text);
        var level = request.MaxLevel > 0 || request.Verbose ? request.MaxLevel : Fitting(sections);
        var rows = HeadingRows(sections, level);
        var shown = Math.Min(rows.Count, request.Range.MaxLines);
        var response = new ResponseBuilder("read_text", label + " headings").Verbose(request.Verbose);

        response.Summary(shown, rows.Count, "sections", "maxLines= or maxLevel=");

        if (level > 0 && request.MaxLevel is 0)
            response.Note(Folded(level, sections.Count - rows.Count));

        for (var index = 0; index < shown; index++)
            response.Line(rows[index]);

        return Result.Ok(response.ToString());
    }

    private static Result<string> Slice(string path, string text, string heading, ReadRequest request)
    {
        var located = DocumentOutline.Locate(DocumentOutline.Headings(text), heading, request.Occurrence);

        return located.IsOk
            ? Result.Ok(Render(
                path,
                text,
                request.Range with { Start = located.Value!.StartLine, End = located.Value!.EndLine },
                request,
                sectionScoped: true))
            : Result.Fail<string>(located.Error!);
    }

    private static string Render(string path, string text, LineRange range, ReadRequest request, bool sectionScoped = false)
    {
        var keepsBlanks = TextCompressor.KeepsBlankLines(Located(path)) || TextCompressor.HasMultilineLiteral(text);
        var selection = Collect(text, range, new ReadFormat(request.Verbose, keepsBlanks));

        if (sectionScoped)
            selection = selection with { TotalLines = SectionLines(range, selection.TotalLines) };

        var response = new ResponseBuilder("read_text", path).Verbose(request.Verbose);

        response.Summary(selection.CoveredLines, ReachableLines(selection), "lines");

        if (selection.NextLine is 0 && selection.Lines.Count < selection.CoveredLines)
            response.Note(CondensedMarker);

        if (!request.Verbose && IsOutside(path))
            response.Note(OutsideMarker);

        AppendPastEnd(response, range, selection);

        foreach (var line in selection.Lines)
            response.Line(line);

        AppendContinuation(response, path, selection, range);
        AppendSections(response, path, text, request, selection);
        AppendOutlinePrice(response, path, text, request, selection);

        return response.ToString();
    }
    private static void AppendContinuation(ResponseBuilder response, string path, LineSelection selection, LineRange range)
    {
        if (selection.CutLine is not 0)
        {
            response.Note(string.Create(
                CultureInfo.InvariantCulture,
                $"line {selection.CutLine} was cut mid-way to fit maxChars; raise maxChars to see the rest of it, because a line range cannot resume inside a line"));
        }

        if (selection.NextLine is 0)
            return;

        response.Note(Resumed(selection, range));

        if (range.Budget >= MaxResponseCharacters && selection.Lines.Count < range.MaxLines)
            response.Note(CeilingNote);

        AppendOutlineSteer(response, path);
    }

    private static ReadOnlySpan<char> Located(string label) => IsOutside(label)
        ? label.AsSpan(0, label.Length - OutsideSuffix.Length)
        : label;

    private static bool IsOutside(string label) => label.EndsWith(OutsideSuffix, StringComparison.Ordinal);

    private const string OutsideMarker = "outside-workspace";

    private static LineSelection Collect(string text, LineRange range, ReadFormat format)
    {
        var total = CountLines(text);
        var lines = new List<string>(Math.Min(range.MaxLines, 512));
        var budget = range.Budget;
        var number = 0;
        var previous = -1;
        var covered = 0;
        var last = 0;
        var shortened = 0;
        var clipped = false;

        foreach (var line in text.AsSpan().EnumerateLines())
        {
            number++;

            if (number > total)
                break;

            if (!range.Covers(number))
                continue;

            if (lines.Count >= range.MaxLines || budget <= 0)
            {
                clipped = true;

                break;
            }

            covered++;
            last = number;

            var emitted = format.Verbose ? line : line.TrimEnd();

            if (emitted.Length > budget)
                shortened = number;

            if (Dropped(line, format))
                continue;

            var rendered = Emit(number, emitted, budget, number % GutterStride is 0 || number != previous + 1);

            lines.Add(rendered);
            budget -= Math.Min(rendered.Length + 1, budget);
            previous = number;
        }

        return new LineSelection(lines, total, covered, Continuation(clipped, last, total), shortened);
    }

    private static int Continuation(bool clipped, int last, int total) => (clipped, last) switch
    {
        (false, _) or (_, 0) => 0,
        _ when last >= total => 0,
        _ => last + 1,
    };

    private static bool Dropped(ReadOnlySpan<char> line, ReadFormat format) =>
        !format.Verbose && !format.KeepsBlankLines && line.TrimEnd().IsEmpty;

    private static string Emit(int number, ReadOnlySpan<char> line, int budget, bool numbered) => line.Length > budget || numbered
        ? Numbered(number, line, budget)
        : new string(line);

    private readonly record struct ReadFormat(bool Verbose, bool KeepsBlankLines);

    private static string Numbered(int number, ReadOnlySpan<char> line, int budget) => line.Length <= budget
        ? string.Create(CultureInfo.InvariantCulture, $"{number}: {line}")
        : string.Create(CultureInfo.InvariantCulture, $"{number}: {line[..budget]}... (+{line.Length - budget} chars)");

    public readonly record struct ReadRequest(LineRange Range, bool Headings, string? Section, bool Verbose = false, int Tail = 0, bool Bytes = false, long Length = 0, IReadOnlyList<string>? Columns = null, int Occurrence = 0, int MaxLevel = 0, bool Tokens = false, int Characters = 0, int CellChars = 0, bool Stamp = false, long Ticks = 0, string? Select = null);

    public readonly record struct EditRequest(string OldText, string NewText, string? Section, bool DryRun, bool Force, bool Verbose, int Occurrence = 0, string? Place = null, string? ToPath = null, string? Row = null, int Context = 0, bool ReplaceAll = false, bool AllowErrors = false, IReadOnlyList<string>? Usings = null, bool AllowPolicy = false)
    {
        public IReadOnlyDictionary<string, HashSet<string>>? Unneeded { get; init; }
    }

    public readonly record struct LineRange(int Start, int End, int MaxLines, int MaxChars = DefaultResponseCharacters, IReadOnlyList<LineSpan>? Spans = null)
    {
        public int Budget => MaxChars > 0 ? MaxChars : DefaultResponseCharacters;

        public bool Covers(int line)
        {
            if (Spans is not { Count: > 0 } spans)
                return line >= Math.Max(1, Start) && line <= (End <= 0 ? int.MaxValue : End);

            for (var index = 0; index < spans.Count; index++)
            {
                if (spans[index].Covers(line))
                    return true;
            }

            return false;
        }
    }

    private readonly record struct LineSelection(
        IReadOnlyList<string> Lines,
        int TotalLines,
        int CoveredLines,
        int NextLine,
        int CutLine = 0);
    private static int CountLines(ReadOnlySpan<char> text)
    {
        if (text.Length is 0)
            return 0;

        var count = 1;
        var start = 0;

        while (text[start..].IndexOf('\n') is var offset and >= 0)
        {
            start += offset + 1;

            if (start >= text.Length)
                return count;

            count++;
        }

        return count;
    }
    private static async Task<Result<string>?> GatedAsync(
        LoadedWorkspace workspace,
        string path,
        string full,
        string content,
        TextWrite write,
        CancellationToken cancellationToken)
    {
        if (!SourceFile.IsCSharp(path))
            return null;

        if (await StagedAsync(workspace, path, full, content, cancellationToken).ConfigureAwait(false) is not { } staged)
            return null;

        var options = new EditOptions("write_text", write.DryRun, write.AllowErrors, write.Verbose, AllowPolicy: write.AllowPolicy, Restored: write.Restored);

        return await EditGate.ApplyAsync(workspace, staged.Updated, staged.Ids, options, cancellationToken).ConfigureAwait(false);
    }

    private static Result<string> Readable(LoadedWorkspace workspace, string path) =>
            Path.IsPathRooted(path) && !PathBoundary.Contains(workspace.Root, Path.GetFullPath(path))
                ? Result.Ok(Path.GetFullPath(path))
                : PathGuard.Resolve(workspace, path);

    private static string Unique(Dictionary<string, int> seen, string slug)
    {
        if (!seen.TryGetValue(slug, out var used))
        {
            seen[slug] = 0;

            return slug;
        }

        seen[slug] = used + 1;

        return string.Create(CultureInfo.InvariantCulture, $"{slug}-{used + 1}");
    }

    public static Task<Result<string>> ReadOutsideAsync(string path, ReadRequest request, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);

        return PresentFileAsync(full, Outside(full), request, cancellationToken);
    }

    public static Task<Result<string>>? ReadUnderAsync(string root, string path, ReadRequest request, CancellationToken cancellationToken) =>
        PathGuard.Resolve(root, path) is { IsOk: true, Value: { } full } && File.Exists(full)
            ? PresentFileAsync(full, path, request, cancellationToken)
            : null;

    private static string Outside(string full) => full + OutsideSuffix;

    private static async Task<Result<string>> PresentFileAsync(
                string full,
                string label,
                ReadRequest request,
                CancellationToken cancellationToken)
    {
        var file = new FileInfo(full);

        if (!file.Exists)
            return Result.Fail<string>(Errors.DocumentNotFound(label));

        try
        {
            return await DecodedAsync(file, label, request, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException failure) when (SharingViolation(failure))
        {
            return Result.Fail<string>(Errors.FileLocked(label));
        }
    }

    private const int SharingViolationCode = 32;
    private const int LockViolationCode = 33;

    private static async Task<Result<string>> DecodedAsync(FileInfo file, string label, ReadRequest request, CancellationToken cancellationToken)
    {
        var probe = await BinaryContent.ProbeAsync(file.FullName, label, cancellationToken).ConfigureAwait(false);

        if (probe.Refusal is { } binary)
            return binary;

        var text = await SharedTextAsync(file.FullName, probe.Utf16, cancellationToken).ConfigureAwait(false);
        var presented = Present(file.FullName, label, text, request with { Length = file.Length, Characters = text.Length, Ticks = file.LastWriteTimeUtc.Ticks });

        return probe.Utf16 is null || !presented.IsOk
            ? presented
            : Result.Ok(presented.Value! + "\nHEURISTIC decoded as " + probe.Utf16.WebName + " - this file carries no byte order mark, and every zero byte of the probe sat at the same offset of a printable pair");
    }

    private static async Task<string> SharedTextAsync(string full, Encoding? encoding, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(full, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.ReadWrite | FileShare.Delete,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
        });
        if (encoding is null)
            return await EncodedFile.TextAsync(stream, cancellationToken).ConfigureAwait(false);

        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true);

        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static bool SharingViolation(IOException failure) => (failure.HResult & 0xFFFF) is SharingViolationCode or LockViolationCode;

    private const string OutsideSuffix = "  " + OutsideMarker;

    public static async Task<Result<string>> DeleteAsync(
        LoadedWorkspace workspace,
        string path,
        bool dryRun,
        bool force,
        bool recursive,
        CancellationToken cancellationToken)
    {
        var resolved = PathGuard.Resolve(workspace, path);

        if (!resolved.IsOk)
            return Result.Fail<string>(resolved.Error!);

        var full = resolved.Value!;

        if (await WriteRefusal.ForFilesAsync(workspace.Root, Directory.Exists(full) ? Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories) : [full], cancellationToken).ConfigureAwait(false) is { } guarded)
            return Result.Fail<string>(guarded);

        if (!File.Exists(full) && Directory.Exists(full))
            return RemovedDirectory(workspace, path, full, dryRun, recursive, force);

        if (SourceFile.Reject(path, full, force) is { } refusal)
            return refusal;

        if (!File.Exists(full))
            return Result.Fail<string>(Errors.DocumentNotFound(path));

        if (DocumentLookup.Find(workspace, path) is { } document)
            return await RemovedAsync(workspace, document, path, dryRun, cancellationToken).ConfigureAwait(false);

        if (!dryRun)
            File.Delete(full);

        return Result.Ok(Removed(path, dryRun));
    }

    private static async Task<Result<string>> RemovedAsync(
        LoadedWorkspace workspace,
        Microsoft.CodeAnalysis.Document document,
        string path,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        if (dryRun)
            return Result.Ok(Removed(path, true));

        var applied = await EditGate.ApplyAsync(
            workspace,
            workspace.Solution.RemoveDocument(document.Id),
            [document.Id],
            new EditOptions("write_text", false, true, false),
            cancellationToken).ConfigureAwait(false);

        if (!applied.IsOk)
            return applied;

        if (document.FilePath is { Length: > 0 } file && File.Exists(file))
            File.Delete(file);

        return Result.Ok(Removed(path, false));
    }

    private static string Removed(string path, bool dryRun) => string.Create(
        CultureInfo.InvariantCulture,
        $"write_text {(dryRun ? "dryRun" : "deleted")}  {path}");

    private static void AppendPastEnd(ResponseBuilder response, LineRange range, LineSelection selection)
    {
        if (selection.CoveredLines is not 0)
            return;

        var note = range.Spans is { Count: > 0 }
            ? string.Create(CultureInfo.InvariantCulture, $"every ranges= entry is past the last line (total={selection.TotalLines})")
            : range.Start > selection.TotalLines
                ? string.Create(CultureInfo.InvariantCulture, $"startLine={range.Start} is past the last line (total={selection.TotalLines})")
                : null;

        if (note is not null)
            response.Note(note);
    }

    private static string Dedented(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            var trimmed = line.Trim();
            if (!trimmed.IsEmpty)
                builder.Append(trimmed).Append('\n');
        }

        return builder.ToString();
    }

    private static bool MatchesDedented(string before, string oldText)
    {
        var needle = Dedented(oldText);

        return needle.Length is not 0 && Dedented(before).Contains(needle, StringComparison.Ordinal);
    }

    public readonly record struct TextEdit(string? OldText = null, string? NewText = null, string? Section = null, int Occurrence = 0, string? Path = null, string? Place = null, bool Force = false, bool ReplaceAll = false);

    public readonly record struct TextEditGroup(string Path, IReadOnlyList<TextEdit> Edits);

    private static async Task<Result<(string Full, string Before)>> OpenedAsync(
        LoadedWorkspace workspace,
        string path,
        bool force,
        CancellationToken cancellationToken)
    {
        var resolved = Writable(workspace, path, force);

        if (!resolved.IsOk)
            return Result.Fail<(string, string)>(resolved.Error!);

        var full = resolved.Value!;

        if (SourceFile.Reject(workspace, path, full, force) is { } refusal)
            return Result.Fail<(string, string)>(refusal.Error!);

        if (!File.Exists(full))
            return Result.Fail<(string, string)>(Errors.DocumentNotFound(path));

        return Result.Ok((full, await EncodedFile.TextAsync(full, cancellationToken).ConfigureAwait(false)));
    }

    private static string Failed(int number, TerseError error) => string.Create(
        CultureInfo.InvariantCulture,
        $"FAILED edit {number}  {error.Code}: {error.Message}\n  remedy: {error.Remedy}");

    private static EditRequest Requested(TextEdit edit, EditRequest request) => new(
        edit.OldText ?? string.Empty,
        edit.NewText ?? string.Empty,
        edit.Section,
        request.DryRun,
        request.Force,
        request.Verbose,
        edit.Occurrence,
        edit.Place,
        ReplaceAll: edit.ReplaceAll);

    private static string BatchResponse(
        string path,
        ReadOnlySpan<char> label,
        string before,
        string after,
        List<string> failures,
        List<string> notes,
        int applied,
        int total,
        EditRequest request)
    {
        var response = new ResponseBuilder("edit_text", request.DryRun ? "dryRun" : "applied").Verbose(request.Verbose);
        var full = request.DryRun || request.Verbose;
        var report = full ? UnifiedDiff.Report(path, before, after) : new DiffReport(string.Empty, UnifiedDiff.ChangedLines(before, after));
        var summary = string.Create(
            CultureInfo.InvariantCulture,
            $"{label}  changedLines={report.ChangedLines}  edits={applied}/{total}{SkillBudget.Trailer(path, before, after)}");

        if (!request.DryRun && !request.Verbose && failures.Count is 0 && notes.Count is 0)
            return Windowed(response.Line(summary), before, after, request.Context);

        response.Line(summary);

        if (request.DryRun)
            response.Note("dryRun");

        foreach (var note in notes)
            response.Note(note);

        foreach (var failure in failures)
            response.Note(failure);

        if (full)
            response.Line(report.Text);

        return response.ToString();
    }

    private static async Task<Result<BatchEdit>> RewrittenAsync(
        LoadedWorkspace workspace,
        string path,
        IReadOnlyList<TextEdit> edits,
        EditRequest request,
        CancellationToken cancellationToken)
    {
        var opened = await OpenedAsync(workspace, path, request.Force, cancellationToken).ConfigureAwait(false);

        if (!opened.IsOk)
            return Result.Fail<BatchEdit>(opened.Error!);

        var (full, before) = opened.Value;
        List<string> notes = workspace.Contains(full) ? [] : ["outside-workspace  " + full];
        var (after, failed, applied, missed) = Rewritten(before, edits, request, notes, ElidedSearch.Literal(path));

        var imported = applied > 0 ? await ImportedAsync(workspace, path, after, request, cancellationToken).ConfigureAwait(false) : after;

        return Result.Ok(new BatchEdit(Pending(workspace, path, full, before, imported), new BatchTally(failed, notes, applied, edits.Count, missed), request));
    }

    private static int ReachableLines(LineSelection selection) =>
        selection.NextLine is 0 ? selection.CoveredLines : selection.TotalLines;

    public static async Task<Result<BatchAnswer>> EditTextGroupedAsync(
        LoadedWorkspace workspace,
        IReadOnlyList<TextEditGroup> groups,
        EditRequest request,
        CancellationToken cancellationToken)
    {
        var (rewrites, pending) = await PrunedRewritesAsync(workspace, groups, request, cancellationToken).ConfigureAwait(false);
        var policy = await PolicedAsync(workspace, Unpoliced(rewrites, request is { AllowErrors: true, DryRun: true } ? [] : pending), request.DryRun, request.AllowPolicy, cancellationToken).ConfigureAwait(false);

        if (!policy.IsOk)
            return Result.Fail<BatchAnswer>(policy.Error!);

        var gated = await CompileGatedAsync(workspace, pending, Markup(rewrites), request, cancellationToken).ConfigureAwait(false);

        if (gated is { IsOk: false, Error: { } rejected })
            return Result.Fail<BatchAnswer>(rejected);

        var answer = await AnsweredAsync(workspace, rewrites, gated is null ? [] : pending, gated, cancellationToken).ConfigureAwait(false);

        return Result.Ok(answer with { Text = Policed(policy.Value!, request.DryRun, answer.Text) });
    }

    private static async Task<(List<(string Path, Result<BatchEdit> Rewrite)> Rewrites, List<PendingWrite> Pending)> RewritesAsync(
        LoadedWorkspace workspace,
        IReadOnlyList<TextEditGroup> groups,
        EditRequest request,
        CancellationToken cancellationToken)
    {
        var rewrites = new List<(string Path, Result<BatchEdit> Rewrite)>(groups.Count);
        var pending = new List<PendingWrite>(groups.Count);

        foreach (var group in groups)
        {
            var forced = Forced(request, group.Edits);
            var rewrite = CreatedText(workspace, group) is { } content
                ? await CreatedAsync(workspace, group.Path, content, forced, cancellationToken).ConfigureAwait(false)
                : await RewrittenAsync(workspace, group.Path, group.Edits, forced, cancellationToken).ConfigureAwait(false);

            if (rewrite is { IsOk: true, Value: var edit })
                Gateable(edit.Write, pending);

            rewrites.Add((group.Path, rewrite));
        }

        return (rewrites, pending);
    }

    private static async Task<IReadOnlyDictionary<string, HashSet<string>>> UnneededAsync(LoadedWorkspace workspace, List<PendingWrite> pending, EditRequest request, CancellationToken cancellationToken)
    {
        if (request.Usings is not { Count: > 0 } usings)
            return new Dictionary<string, HashSet<string>>(0);

        PrunedText[] texts = [.. pending.Select(Pruned).OfType<PrunedText>()];

        return await UsingPruning.UnneededAsync(WithCreated(workspace.Solution, pending), texts, usings, cancellationToken).ConfigureAwait(false);
    }

    public readonly record struct FileWrite(string Path, string Content, bool Force = false);

    private readonly record struct PendingWrite(
            string Path,
            string Full,
            string Before,
            string After,
            Microsoft.CodeAnalysis.DocumentId? Document,
            bool IsNew,
            string? Ending = null)
    {
        public bool Gated { get; init; }
    }

    private static async Task<Result<PendingWrite>> PreparedAsync(
        LoadedWorkspace workspace,
        FileWrite file,
        bool force,
        CancellationToken cancellationToken)
    {
        var resolved = Writable(workspace, file.Path, force || file.Force);

        if (!resolved.IsOk)
            return Result.Fail<PendingWrite>(resolved.Error!);

        var full = resolved.Value!;

        if (SourceFile.Reject(workspace, file.Path, full, force || file.Force) is { } refusal)
            return Result.Fail<PendingWrite>(refusal.Error!);

        var (before, after, ending) = await AdoptedAsync(workspace, full, file.Content, cancellationToken).ConfigureAwait(false);

        return Result.Ok(Pending(workspace, file.Path, full, before, after) with { Ending = ending });
    }

    private static async Task<Result<string>?> GateManyAsync(
        LoadedWorkspace workspace,
        List<PendingWrite> pending,
        EditOptions options,
        CancellationToken cancellationToken)
    {
        var documents = pending.FindAll(entry => entry.Document is not null);

        if (documents.Count is 0)
            return null;

        var updated = await WithMarkupAsync(workspace.Solution, pending, cancellationToken).ConfigureAwait(false);
        var ids = new List<Microsoft.CodeAnalysis.DocumentId>(documents.Count);

        foreach (var entry in documents)
        {
            updated = await StagedIntoAsync(workspace, updated, entry, cancellationToken).ConfigureAwait(false);
            ids.AddRange(entry.IsNew ? updated.GetDocumentIdsWithFilePath(entry.Full) : LinkedIds(workspace.Solution, entry.Document!));
        }

        return await EditGate.ApplyAsync(workspace, updated, ids, options with { Markup = Paired(workspace.Solution, pending) }, cancellationToken).ConfigureAwait(false);
    }

    public static async Task<Result<string>> WriteTextManyAsync(
            LoadedWorkspace workspace,
            IReadOnlyList<FileWrite> files,
            bool dryRun,
            bool force,
            bool allowErrors,
            bool verbose,
            bool allowPolicy,
            bool overwrite,
            CancellationToken cancellationToken)
    {
        if (Unforced(workspace, files, force) is { } unforced)
            return Result.Fail<string>(unforced);

        var pending = new List<PendingWrite>(files.Count);

        foreach (var file in files)
        {
            var prepared = await PreparedAsync(workspace, file, force, cancellationToken).ConfigureAwait(false);

            if (!prepared.IsOk)
                return Result.Fail<string>(prepared.Error!);

            if (!overwrite && ReplacedContent.Measure(prepared.Value.Before, prepared.Value.After) is { Unrelated: true } overlap)
                return Result.Fail<string>(ReplacedContent.Refusal(file.Path, overlap));

            pending.Add(prepared.Value);
        }

        var policy = await PolicedAsync(workspace, [.. pending.Where(entry => entry.Document is null).Select(entry => new PolicySource(entry.Full, entry.Before, entry.After))], dryRun, allowPolicy, cancellationToken).ConfigureAwait(false);

        if (!policy.IsOk)
            return Result.Fail<string>(policy.Error!);

        var gated = await GateManyAsync(workspace, pending, new EditOptions("write_text", dryRun, allowErrors, verbose, AllowPolicy: allowPolicy), cancellationToken).ConfigureAwait(false);

        if (gated is { IsOk: false })
            return gated.Value;

        var rendered = new List<string>((pending.Count * 3) + 1);

        if (gated is { } applied)
            rendered.Add(applied.Value!);

        var refused = 0;

        foreach (var entry in pending)
        {
            var line = await PlainAsync(workspace, entry with { Gated = gated is not null }, dryRun, verbose, cancellationToken).ConfigureAwait(false);
            refused += line.StartsWith("ERROR ", StringComparison.Ordinal) ? 1 : 0;
            rendered.Add(line);
        }

        foreach (var entry in pending)
        {
            rendered.Add(DroppedDeclarations.Warning(entry.Path, entry.Before, entry.After) ?? string.Empty);
            rendered.Add(entry.Ending is { } ending ? entry.Path + "  " + ending : string.Empty);
        }

        return Result.Ok(Policed(policy.Value!, dryRun, Tallied(rendered, refused, pending.Count)));
    }

    private static async Task<string> PlainAsync(
        LoadedWorkspace workspace,
        PendingWrite entry,
        bool dryRun,
        bool verbose,
        CancellationToken cancellationToken)
    {
        if (entry.Document is not null)
            return string.Empty;

        var inside = workspace.Contains(entry.Full);

        if (!dryRun && Rewrites(entry, inside) && await UnpairedAsync(workspace, entry, cancellationToken).ConfigureAwait(false) is { } overtaken)
            return overtaken.Render();

        return Shown(entry, default(TextWrite) with { DryRun = dryRun, Verbose = verbose }, inside);
    }

    public static long? ByteLength(string? full) =>
            full is { Length: > 0 } && File.Exists(full) ? new FileInfo(full).Length : null;

    public static Result<string> Rendered(string path, string label, string text, ReadRequest request)
    {
        if (request.Select is { Length: > 0 } select)
            return JsonSelection.Rendered(new JsonQuery(label, text, select), request, !request.Verbose && IsOutside(label));

        if (request.Columns is { Count: > 0 } columns)
            return Columned(path, label, text, request, columns);

        if (request.Headings)
            return Outline(path, label, text, request);

        if (request.Section is { Length: > 0 } heading)
            return Slice(label, text, heading, request);

        return Mapped(path, label, text, request) ?? Result.Ok(Render(label, text, Tailed(text, request), request));
    }

    public static string Sized(long bytes) => string.Create(CultureInfo.InvariantCulture, $"bytes={bytes}");

    private static (int Keep, int Resume) Placed(string[] lines, DocumentSection section, string? place)
    {
        if (place is Prepend)
            return (section.StartLine, section.StartLine);

        if (place is not Append)
            return (section.StartLine - 1, section.EndLine);

        var last = section.EndLine;

        while (last > section.StartLine && string.IsNullOrWhiteSpace(lines[last - 1]))
            last--;

        return (last, last);
    }

    private static TerseError? Misplaced(EditRequest request)
    {
        if (request.ReplaceAll && request.Occurrence > 0)
        {
            return Errors.Invalid(
                "replaceAll=true replaces every occurrence, so occurrence= has nothing left to pick",
                "drop occurrence= to replace them all, or drop replaceAll=true to replace the one you counted");
        }

        if (request.ReplaceAll && request.Section is { Length: > 0 })
        {
            return Errors.Invalid(
                "replaceAll=true addresses an oldText anchor, and a section is addressed by its heading",
                "pass oldText with replaceAll=true, or section= alone to replace that section");
        }

        return (request.Place, request.Section) switch
        {
            (null or "", _) => null,
            (not (Append or Prepend), _) => Errors.Invalid(
                "place=" + request.Place + " is not a placement",
                "pass place=append or place=prepend, or omit place to replace the whole section"),
            (_, { Length: > 0 }) => null,
            _ => Errors.Invalid(
                "place was passed without a section, so there is no section to write inside",
                "pass the section too, e.g. section=\"## Commands\" place=append, or anchor the edit with oldText"),
        };
    }

    private const string Append = "append";
    private const string Prepend = "prepend";

    private readonly record struct StagedWrite(
        Microsoft.CodeAnalysis.Solution Updated,
        Microsoft.CodeAnalysis.DocumentId[] Ids);

    private static async Task<StagedWrite?> StagedAsync(
        LoadedWorkspace workspace,
        string path,
        string full,
        string content,
        CancellationToken cancellationToken)
    {
        if (DocumentLookup.Find(workspace, path) is not { } document)
            return Introduced(workspace, full, content);

        var existing = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var encoding = await PreambleAsync(existing.Encoding, document.FilePath!, cancellationToken).ConfigureAwait(false);
        var updated = WithLinkedText(workspace.Solution, document.Id, SourceText.From(content, encoding));

        return new StagedWrite(updated, [.. LinkedIds(workspace.Solution, document.Id)]);
    }

    private static StagedWrite? Introduced(LoadedWorkspace workspace, string full, string content)
    {
        if (CompilingProject(workspace, full) is not { } project)
            return null;

        var id = Microsoft.CodeAnalysis.DocumentId.CreateNewId(project.Id);
        var text = SourceText.From(content, AtomicWrite.EncodingOf(full));

        var added = AddedToTwins(workspace.Solution, id, full, text);

        return new StagedWrite(added, [.. added.GetDocumentIdsWithFilePath(full)]);
    }

    public static Microsoft.CodeAnalysis.Project? CompilingProject(LoadedWorkspace workspace, string full) =>
        workspace.Solution.Projects
            .Where(project => Compiles(project.FilePath, full))
            .OrderByDescending(project => Path.GetDirectoryName(project.FilePath)!.Length)
            .FirstOrDefault(project => ProjectGlobs.Memoized(project.FilePath!));

    private static bool Compiles(string? projectPath, string full) =>
        projectPath is { Length: > 0 }
        && Path.GetDirectoryName(projectPath) is { Length: > 0 } directory
        && PathBoundary.Contains(directory, full)
        && !WorkspaceFiles.IsExcluded(full, directory);

    private static async Task<Microsoft.CodeAnalysis.Solution> StagedIntoAsync(
        LoadedWorkspace workspace,
        Microsoft.CodeAnalysis.Solution updated,
        PendingWrite entry,
        CancellationToken cancellationToken)
    {
        if (entry.IsNew)
        {
            var added = SourceText.From(entry.After, AtomicWrite.EncodingOf(entry.Full));

            return AddedToTwins(updated, entry.Document!, entry.Full, added);
        }

        var document = workspace.Solution.GetDocument(entry.Document)!;
        var existing = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var encoding = await PreambleAsync(existing.Encoding, document.FilePath!, cancellationToken).ConfigureAwait(false);

        return WithLinkedText(updated, entry.Document!, SourceText.From(entry.After, encoding));
    }

    private static PendingWrite Pending(LoadedWorkspace workspace, string path, string full, string before, string after)
    {
        if (!SourceFile.IsCSharp(path))
            return new PendingWrite(path, full, before, after, null, false);

        if (DocumentLookup.Find(workspace, path) is { } document)
            return new PendingWrite(path, full, before, after, document.Id, false);

        return CompilingProject(workspace, full) is { } project
            ? new PendingWrite(path, full, before, after, Microsoft.CodeAnalysis.DocumentId.CreateNewId(project.Id), true)
            : new PendingWrite(path, full, before, after, null, false);
    }

    private static bool EscapedMarkup(string path, string content) =>
        IsMarkup(path)
        && content.Contains("&lt;", StringComparison.Ordinal)
        && !content.Contains('<', StringComparison.Ordinal);

    private static bool IsMarkup(ReadOnlySpan<char> path) =>
        Path.GetExtension(path) is var extension
        && (extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".props", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".targets", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".xml", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".xaml", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".axaml", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".resx", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase));

    private static Result<string> Columned(string path, string label, string text, ReadRequest request, IReadOnlyList<string> columns)
    {
        if (Conflicting(path, label, request) is { } refusal)
            return Result.Fail<string>(refusal);

        var window = Windowed(text, request.Section, request.Occurrence);

        return window.IsOk
            ? MarkdownTable.Projected(label, text, columns, window.Value.Start, window.Value.End, request.Range.MaxLines, request.Section, request.Range.Budget, request.CellChars)
            : Result.Fail<string>(window.Error!);
    }

    private static Result<LineRange> Windowed(string text, string? section, int occurrence)
    {
        if (section is not { Length: > 0 } heading)
            return Result.Ok(default(LineRange));

        var located = DocumentOutline.Locate(DocumentOutline.Headings(text), heading, occurrence);

        return located.IsOk
            ? Result.Ok(new LineRange(located.Value!.StartLine, located.Value!.EndLine, 0))
            : Result.Fail<LineRange>(located.Error!);
    }

    private static TerseError? Conflicting(string path, string label, ReadRequest request)
    {
        if (!DocumentOutline.IsMarkdown(path))
        {
            return Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'{label}' is not markdown, so it has no table columns"),
                "drop columns=, or use get_file_outline for a .cs file");
        }

        if (request.Headings)
        {
            return Errors.Invalid(
                "headings=true and columns= narrow the same file two different ways",
                "pass headings=true for the section map, or columns= for the table rows, not both");
        }

        return request.Range.Start > 0 || request.Range.End > 0 || request.Tail > 0
            ? Errors.Invalid(
                "startLine=, endLine= and tail= do not bound a column projection, which is addressed by table rather than by line",
                "pass section= to scope the projection to one section's tables, or maxLines= to bound the rows")
            : null;
    }

    public static async Task<Result<string>> MoveSectionAsync(
        LoadedWorkspace workspace,
        string path,
        string toPath,
        EditRequest request,
        CancellationToken cancellationToken)
    {
        if (!DocumentOutline.IsMarkdown(path) || !DocumentOutline.IsMarkdown(toPath))
        {
            return Result.Fail<string>(Errors.Invalid(
                "toPath moves a markdown section, and one of the two paths is not markdown",
                "pass two markdown files, or move the text with read_text and write_text"));
        }

        var source = await OpenedAsync(workspace, path, force: false, cancellationToken).ConfigureAwait(false);

        if (!source.IsOk)
            return Result.Fail<string>(source.Error!);

        var destination = await OpenedAsync(workspace, toPath, force: false, cancellationToken).ConfigureAwait(false);

        if (!destination.IsOk)
            return Result.Fail<string>(destination.Error!);

        if (string.Equals(source.Value.Full, destination.Value.Full, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Fail<string>(Errors.Invalid(
                "toPath names the same file as path, so the move would cut the section and append it straight back",
                "pass a different file, or move the section inside one file with section= and place="));
        }

        var cut = Cut(source.Value.Before, request.Section!, request.Occurrence);

        if (!cut.IsOk)
            return Result.Fail<string>(cut.Error!);

        return await WriteTextManyAsync(
            workspace,
            [
                new FileWrite(path, cut.Value.Remainder),
                new FileWrite(toPath, Landed(destination.Value.Before, cut.Value.Section, request.Place)),
            ],
            request.DryRun,
            force: false,
            allowErrors: false,
            request.Verbose,
            allowPolicy: false,
            overwrite: true,
            cancellationToken).ConfigureAwait(false);
    }

    private static Result<SectionCut> Cut(string before, string heading, int occurrence)
    {
        var located = DocumentOutline.Locate(DocumentOutline.Headings(before), heading, occurrence);

        if (!located.IsOk)
            return Result.Fail<SectionCut>(located.Error!);

        var ending = LineEndings.Dominant(before);
        var lines = before.ReplaceLineEndings(ending).Split(ending);
        var start = located.Value.StartLine - 1;
        var end = Math.Min(located.Value.EndLine, lines.Length);
        var remainder = string.Join(ending, lines.Take(start).Concat(lines.Skip(end))).TrimEnd();

        return Result.Ok(new SectionCut(
            string.Join(ending, lines.Skip(start).Take(end - start)).TrimEnd(),
            remainder.Length is 0 ? remainder : remainder + ending));
    }

    private static string Landed(string destination, string section, string? place)
    {
        var ending = LineEndings.Dominant(destination);
        var body = LineEndings.Adopt(section, ending);

        return string.Equals(place, Prepend, StringComparison.Ordinal)
            ? body + ending + ending + destination
            : destination.TrimEnd() + ending + ending + body + ending;
    }

    private readonly record struct SectionCut(string Section, string Remainder);

    private static readonly SearchValues<char> DelimiterCharacters = SearchValues.Create("|-: ");

    private static bool IsTableRow(ReadOnlySpan<char> line)
    {
        var span = line.Trim();

        return span.Length > 1 && span[0] is '|';
    }

    private static bool IsDelimiterRow(ReadOnlySpan<char> line) =>
        IsTableRow(line) && line.Trim().IndexOfAnyExcept(DelimiterCharacters) < 0;

    private static ReadOnlySpan<char> FirstCell(ReadOnlySpan<char> line)
    {
        var body = line.Trim()[1..];
        var end = body.IndexOf('|');

        return end < 0 ? body.Trim() : body[..end].Trim();
    }

    private static bool Leads(ReadOnlySpan<char> cell, ReadOnlySpan<char> identifier)
    {
        var end = cell.IndexOfAny(' ', '\t');
        var token = end < 0 ? cell : cell[..end];

        return token.SequenceEqual(identifier) || token.Trim("*`").SequenceEqual(identifier);
    }

    private static List<int> Rows(string[] lines, ReadOnlySpan<char> identifier, bool leading)
    {
        var matched = new List<int>(2);

        for (var index = 0; index < lines.Length; index++)
        {
            if (IsTableRow(lines[index]) && !IsDelimiterRow(lines[index]) && Addresses(FirstCell(lines[index]), identifier, leading))
                matched.Add(index);
        }

        return matched;
    }

    private static bool Addresses(ReadOnlySpan<char> cell, ReadOnlySpan<char> identifier, bool leading) => leading
        ? Leads(cell, identifier)
        : cell.Contains(identifier, StringComparison.Ordinal);

    internal static List<int> Matching(string[] lines, ReadOnlySpan<char> identifier)
    {
        var leading = Rows(lines, identifier, leading: true);

        return leading.Count > 0 ? leading : Rows(lines, identifier, leading: false);
    }

    private static int LastRowLine(string[] lines)
    {
        for (var index = lines.Length - 1; index >= 0; index--)
        {
            if (IsTableRow(lines[index]))
                return index;
        }

        return -1;
    }

    private static TerseError NoRow(string[] lines, List<int> matched, string identifier) => matched.Count is 0
        ? Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"no markdown table row's first cell contains '{identifier}'"),
            "pass the identifier exactly as the table's first column spells it - read_text columns= lists them")
        : Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"'{identifier}' matches the first cell of {matched.Count} table rows: {Candidates(lines, matched)}"),
            Disambiguation(lines, matched, identifier));

    private static Result<RowCut> CutRow(string before, string identifier)
    {
        var ending = LineEndings.Dominant(before);
        var lines = before.ReplaceLineEndings(ending).Split(ending);
        var matched = Matching(lines, identifier);

        if (matched.Count is not 1)
            return Result.Fail<RowCut>(NoRow(lines, matched, identifier));

        var cut = matched[0];
        var remainder = string.Join(ending, lines.Where((_, index) => index != cut)).TrimEnd();

        return Result.Ok(new RowCut(lines[cut].TrimEnd(), remainder.Length is 0 ? remainder : remainder + ending));
    }

    private static Result<string> LandedRow(string destination, string row)
    {
        var ending = LineEndings.Dominant(destination);
        var lines = destination.ReplaceLineEndings(ending).Split(ending);
        var last = LastRowLine(lines);

        if (last < 0)
        {
            return Result.Fail<string>(Errors.Invalid(
                "toPath holds no markdown table to append the row to",
                "give the target file a table header and delimiter row first, then move the row into it"));
        }

        var landed = lines.Take(last + 1).Append(row.TrimEnd()).Concat(lines.Skip(last + 1));

        return Result.Ok(string.Join(ending, landed).TrimEnd() + ending);
    }

    private readonly record struct RowCut(string Row, string Remainder);

    private static async Task<Result<(string Source, string Destination)>> PairAsync(
        LoadedWorkspace workspace,
        string path,
        string toPath,
        string unit,
        CancellationToken cancellationToken)
    {
        if (!DocumentOutline.IsMarkdown(path) || !DocumentOutline.IsMarkdown(toPath))
        {
            return Result.Fail<(string, string)>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"toPath moves a markdown {unit}, and one of the two paths is not markdown"),
                "pass two markdown files, or move the text with read_text and write_text"));
        }

        var source = await OpenedAsync(workspace, path, force: false, cancellationToken).ConfigureAwait(false);

        if (!source.IsOk)
            return Result.Fail<(string, string)>(source.Error!);

        var destination = await OpenedAsync(workspace, toPath, force: false, cancellationToken).ConfigureAwait(false);

        if (!destination.IsOk)
            return Result.Fail<(string, string)>(destination.Error!);

        return string.Equals(source.Value.Full, destination.Value.Full, StringComparison.OrdinalIgnoreCase)
            ? Result.Fail<(string, string)>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"toPath names the same file as path, so the move would cut the {unit} and append it straight back"),
                "pass a different markdown file"))
            : Result.Ok((source.Value.Before, destination.Value.Before));
    }

    public static Task<Result<string>> MoveRowAsync(
        LoadedWorkspace workspace,
        string path,
        string toPath,
        IReadOnlyList<TextEdit> sourceEdits,
        EditRequest request,
        CancellationToken cancellationToken) =>
        MoveRowsAsync(workspace, path, toPath, [new TextRow(request.Row!, request.NewText)], sourceEdits, request, cancellationToken);

    private static Result<string> Writable(LoadedWorkspace workspace, string path, bool force)
    {
        if (!Path.IsPathRooted(path))
            return PathGuard.Resolve(workspace, path);

        var full = Path.GetFullPath(path);

        if (workspace.Contains(full))
            return Result.Ok(full);

        return force ? Result.Ok(full) : Result.Fail<string>(Errors.OutsideWrite(full));
    }

    private static async Task<(string Before, string After, string? Note)> AdoptedAsync(
            LoadedWorkspace workspace,
            string full,
            string content,
            CancellationToken cancellationToken)
    {
        var exists = File.Exists(full);
        var before = exists ? await EncodedFile.TextAsync(full, cancellationToken).ConfigureAwait(false) : string.Empty;
        var ending = exists
            ? new ChosenEnding(LineEndings.Dominant(before), Own: true)
            : await NewFileEnding.ChooseAsync(full, content, workspace.Contains(full) ? workspace.LineEnding : null, cancellationToken).ConfigureAwait(false);
        var (after, note) = await FileEnding.KeptAsync(full, exists, before, LineEndings.Adopt(content, ending.Text), cancellationToken).ConfigureAwait(false);

        return (before, after, ending.Own ? note : LineEndings.Converted(content, ending.Text));
    }

    private static async Task<Result<string>> InsideAsync(
                LoadedWorkspace workspace,
                string path,
                string full,
                string content,
                TextWrite write,
                CancellationToken cancellationToken)
    {
        var (before, after, ending) = await AdoptedAsync(workspace, full, content, cancellationToken).ConfigureAwait(false);

        if (!write.Overwrite && ReplacedContent.Measure(before, after) is { Unrelated: true } overlap)
            return Result.Fail<string>(ReplacedContent.Refusal(path, overlap));

        var dropped = write.Restored ? null : DroppedDeclarations.Warning(path, before, after);
        var quiet = !write.DryRun && !write.Verbose;

        if (await GatedAsync(workspace, path, full, after, write, cancellationToken).ConfigureAwait(false) is { } gated)
            return gated.IsOk ? Result.Ok(DroppedDeclarations.Warned(ReplacedContent.Marked(DroppedDeclarations.Warned(gated.Value!, dropped), before, after, quiet), ending)) : gated;

        var policy = await PolicedAsync(workspace, [new PolicySource(full, before, after)], write.DryRun, write.AllowPolicy, cancellationToken).ConfigureAwait(false);

        if (!policy.IsOk)
            return Result.Fail<string>(policy.Error!);

        if (!write.DryRun && !string.Equals(before, after, StringComparison.Ordinal) && await StoredIfUnchangedAsync(workspace, full, before, after, cancellationToken).ConfigureAwait(false) is { } overtaken)
            return Result.Fail<string>(overtaken);

        return Result.Ok(Policed(policy.Value!, write.DryRun, DroppedDeclarations.Warned(ReplacedContent.Marked(DroppedDeclarations.Warned(Shown(new PendingWrite(path, full, before, after, null, false), write, inside: true), dropped), before, after, quiet), ending)));
    }

    private static async Task<Result<string>> OutsideWriteAsync(
            LoadedWorkspace workspace,
            string full,
            string content,
            TextWrite write,
            CancellationToken cancellationToken)
    {
        var (before, after, ending) = await AdoptedAsync(workspace, full, content, cancellationToken).ConfigureAwait(false);
        var policy = await PolicedAsync(workspace, [new PolicySource(full, before, after)], write.DryRun, write.AllowPolicy, cancellationToken).ConfigureAwait(false);

        if (!policy.IsOk)
            return Result.Fail<string>(policy.Error!);

        if (!write.DryRun && !string.Equals(before, after, StringComparison.Ordinal) && await StoredIfUnchangedAsync(workspace, full, before, after, cancellationToken).ConfigureAwait(false) is { } overtaken)
            return Result.Fail<string>(overtaken);

        return Result.Ok(Policed(policy.Value!, write.DryRun, DroppedDeclarations.Warned(Shown(new PendingWrite(full, full, before, after, null, false), write, inside: false), ending)));
    }

    private static void AppendSections(ResponseBuilder response, string path, string text, ReadRequest request, LineSelection selection)
    {
        if (selection.NextLine is not 0 || !Whole(request) || !DocumentOutline.IsMarkdown(Located(path)))
            return;

        var sections = DocumentOutline.Headings(text);

        if (sections.Count is 0)
            return;

        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"sections={sections.Count} - address one with read_text or edit_text section=\"{sections[0].Title}\" instead of an oldText anchor{Named(sections)}"));
    }

    private static void AppendOutlinePrice(ResponseBuilder response, string path, string text, ReadRequest request, LineSelection selection)
    {
        if (!request.Verbose || selection.NextLine is not 0 || !Whole(request) || !SourceFile.IsCSharp(Located(path)))
            return;

        var outline = OutlineService.FromText(new string(Located(path)), text, signatures: true, ids: "short", usings: false);

        if (!outline.IsOk)
            return;

        response.Note(string.Create(
            CultureInfo.InvariantCulture,
            $"this read cost {(text.Length + 3) / 4} tokens; get_file_outline path={Located(path)} costs {(outline.Value!.Length + 3) / 4}"));
    }

    private static bool Whole(ReadRequest request) => !request.Headings
    && request.Section is not { Length: > 0 }
    && request.Columns is not { Count: > 0 }
    && request.Tail is 0
    && request.Range.Start <= 0
    && request.Range.End <= 0
    && request.Range.Spans is not { Count: > 0 };

    private static string Named(IReadOnlyList<DocumentSection> sections)
    {
        if (sections.Count is 1)
            return string.Empty;

        var text = new StringBuilder(": ");

        for (var index = 1; index < Math.Min(sections.Count, MaxNamedSections); index++)
            text.Append(index is 1 ? string.Empty : " | ").Append(sections[index].Title);

        return sections.Count > MaxNamedSections ? text.Append(" | ...").ToString() : text.ToString();
    }

    private const int MaxNamedSections = 6;

    public readonly record struct TextRow(string? Row = null, string? NewText = null);

    public static async Task<Result<string>> MoveRowsAsync(
        LoadedWorkspace workspace,
        string path,
        string toPath,
        IReadOnlyList<TextRow> rows,
        IReadOnlyList<TextEdit> sourceEdits,
        EditRequest request,
        CancellationToken cancellationToken)
    {
        var pair = await PairAsync(workspace, path, toPath, "table row", cancellationToken).ConfigureAwait(false);

        if (!pair.IsOk)
            return Result.Fail<string>(pair.Error!);

        var moved = Fold(pair.Value.Source, pair.Value.Destination, rows);

        if (!moved.IsOk)
            return Result.Fail<string>(moved.Error!);

        var source = SourceEdited(path, pair.Value.Source, moved.Value.Source, sourceEdits, request);

        return source.IsOk
            ? await WriteTextManyAsync(
                workspace,
                [new FileWrite(path, source.Value!), new FileWrite(toPath, moved.Value.Destination)],
                request.DryRun,
                force: false,
                allowErrors: false,
                request.Verbose,
                allowPolicy: false,
                overwrite: true,
                cancellationToken).ConfigureAwait(false)
            : Result.Fail<string>(source.Error!);
    }

    private static Result<(string Source, string Destination)> Fold(string source, string destination, IReadOnlyList<TextRow> rows)
    {
        var carried = (Source: source, Destination: destination);

        foreach (var row in rows)
        {
            var moved = Moved(carried.Source, carried.Destination, row);

            if (!moved.IsOk)
                return moved;

            carried = moved.Value;
        }

        return Result.Ok(carried);
    }

    private static Result<(string Source, string Destination)> Moved(string source, string destination, TextRow row)
    {
        var cut = CutRow(source, row.Row ?? string.Empty);

        if (!cut.IsOk)
            return Result.Fail<(string, string)>(cut.Error!);

        var landed = LandedRow(destination, row.NewText is { Length: > 0 } ? row.NewText : cut.Value.Row);

        return landed.IsOk
            ? Result.Ok((cut.Value.Remainder, landed.Value!))
            : Result.Fail<(string, string)>(landed.Error!);
    }

    private static List<string> HeadingRows(IReadOnlyList<DocumentSection> sections, int maxLevel)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var rows = new List<string>(sections.Count);

        foreach (var section in sections)
        {
            var anchor = Unique(seen, MarkdownAnchor.Of(section.Heading));

            if (maxLevel is 0 || section.Level <= maxLevel)
            {
                rows.Add(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{section.StartLine}-{section.EndLine}  {section.Heading}  #{anchor}"));
            }
        }

        return rows;
    }

    private static void Sort(Result<string> answer, string path, List<string> applied, List<string> refused, List<string> failures)
    {
        if (answer.IsOk)
        {
            applied.Add(answer.Value!);

            return;
        }

        var error = answer.Error!;

        failures.Add(error.Render());
        refused.Add(string.Create(CultureInfo.InvariantCulture, $"REFUSED {path}: {error.Code} - {error.Message}; remedy: {error.Remedy}"));
    }

    private static bool SplitCarriageReturn(ReadOnlySpan<char> before, int start) =>
        start > 0 && before[start] is '\n' && before[start - 1] is '\r';

    public static string Stamps(ReadRequest request) => (request.Bytes ? "\n" + Sized(request.Length) : string.Empty)
            + (request.Tokens ? "\n" + Counted(request.Characters) : string.Empty)
            + (request.Stamp ? "\n" + Marked(request.Ticks) : string.Empty);

    public static string Counted(int characters) => string.Create(CultureInfo.InvariantCulture, $"tokens={SkillBudget.Estimated(characters)}");

    public static async Task<int?> CharacterLengthAsync(string? full, CancellationToken cancellationToken)
    {
        if (full is not { Length: > 0 } || !File.Exists(full))
            return null;

        await using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, CountBufferChars, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var reader = new StreamReader(stream);

        return await CountedAsync(reader, cancellationToken).ConfigureAwait(false);
    }

    private const int CountBufferChars = 8192;

    private static async Task<int> CountedAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var buffer = ArrayPool<char>.Shared.Rent(CountBufferChars);

        try
        {
            var characters = 0;
            var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);

            while (read > 0)
            {
                characters += read;
                read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            return characters;
        }
        finally
        {
            ArrayPool<char>.Shared.Return(buffer);
        }
    }

    private static int HeadLength(ReadOnlySpan<char> text, bool midLine) =>
        !midLine ? 0 : text.IndexOf('\n') is var at and >= 0 ? at + 1 : text.Length;

    private static bool AtDepth(ReadOnlySpan<char> newText, int depth) =>
        newText.IsWhiteSpace() || SnippetSearch.Lead(newText).Length >= depth;

    private static string Indented(ReadOnlySpan<char> text, string indent)
    {
        var builder = new StringBuilder(text.Length + (indent.Length * 4));
        var first = true;

        foreach (var line in text.EnumerateLines())
        {
            if (!first)
                builder.Append('\n');

            first = false;

            if (!line.IsWhiteSpace())
                builder.Append(indent);

            builder.Append(line);
        }

        return builder.ToString();
    }

    private static string Repositioned(string before, string newText, SnippetMatch match, string oldText, List<string> notes) =>
        match.Shifted ? Rebased(newText, match, oldText, notes) : Reindented(before, newText, match, oldText, notes);

    private static string Rebased(string newText, SnippetMatch match, string oldText, List<string> notes)
    {
        var head = HeadLength(newText, midLine: true);
        var line = newText.AsSpan(0, head);
        var rest = newText.AsSpan(head);
        var moved = Reshifted(rest, oldText.AsSpan(HeadLength(oldText, midLine: true)), match);

        notes.Add(moved is null
            ? "NOTE oldText matched with its first line at the file's own column, and newText was written as given below it"
            : string.Create(CultureInfo.InvariantCulture, $"NOTE oldText matched with its first line at the file's own column and every other line shifted by {(match.Outdent > 0 ? -match.Outdent : match.Indent?.Length ?? 0)} column(s), and newText was re-indented the same way"));

        return string.Concat(line[(line.IndexOfAnyExcept(' ', '\t') is var at and >= 0 ? at : line.Length)..], moved is null ? rest : moved.AsSpan());
    }

    private static string? Reshifted(ReadOnlySpan<char> rest, ReadOnlySpan<char> oldRest, SnippetMatch match)
    {
        var anchored = SnippetSearch.Lead(oldRest).Length;

        return rest.IsWhiteSpace() ? null : match switch
        {
            { Outdent: > 0 and var outdent } when SnippetSearch.Lead(rest).Length >= anchored => Outdented(rest, outdent),
            { Indent: { Length: > 0 } indent } when !AtDepth(rest, indent.Length + anchored) => Indented(rest, indent),
            _ => null,
        };
    }

    private static string? Outdented(ReadOnlySpan<char> text, int columns)
    {
        var builder = new StringBuilder(text.Length);
        var first = true;

        foreach (var line in text.EnumerateLines())
        {
            if (!first)
                builder.Append('\n');

            first = false;

            if (!line.IsWhiteSpace() && SnippetSearch.Depth(line) < columns)
                return null;

            builder.Append(line.IsWhiteSpace() ? line : line[columns..]);
        }

        return builder.ToString();
    }

    private static string Realigned(int columns, bool loose, bool shifted) => (loose, shifted) switch
    {
        (true, true) => string.Create(CultureInfo.InvariantCulture, $"NOTE oldText matched ignoring indentation and blank lines, and newText was re-indented by {columns} column(s) to the matched block; blank lines inside the match were replaced too"),
        (true, false) => "NOTE oldText matched ignoring indentation and blank lines; blank lines inside the match were replaced too",
        _ => string.Create(CultureInfo.InvariantCulture, $"NOTE oldText matched after re-indenting by {columns} column(s) - it was pasted from a dedented payload such as get_symbol_source, and newText was re-indented to match the file"),
    };

    private static string Reindented(string before, string newText, SnippetMatch match, string oldText, List<string> notes)
    {
        var indent = match.Indent ?? string.Empty;
        var head = HeadLength(newText, match.MidLine);
        var rest = newText.AsSpan(head);
        var shifted = indent.Length > 0 && !AtDepth(rest, indent.Length + SnippetSearch.Lead(oldText.AsSpan(HeadLength(oldText, match.MidLine))).Length);

        if (match.Elided)
            notes.Add(Elision(before, match));

        if (match.Interior)
            notes.Add(Widened(before, match, oldText, shifted));
        else if (match.Loose || shifted)
            notes.Add(Realigned(indent.Length, match.Loose, shifted));

        return !shifted ? newText
            : head is 0 ? Indented(rest, indent)
            : string.Concat(newText.AsSpan(0, head), Indented(rest, indent));
    }

    private const int MaxDirectoryEntries = 4;

    private static Result<string> RemovedDirectory(LoadedWorkspace workspace, string path, string full, bool dryRun, bool recursive, bool force)
    {
        if (recursive)
            return RemovedTree(workspace, path, full, dryRun, force);

        var held = new List<string>(MaxDirectoryEntries + 1);

        foreach (var entry in Directory.EnumerateFileSystemEntries(full))
        {
            held.Add(new string(Path.GetFileName(entry.AsSpan())));

            if (held.Count > MaxDirectoryEntries)
                break;
        }

        if (held.Count > 0)
        {
            return Result.Fail<string>(Errors.Invalid(
                "'" + path + "' is a directory and it is not empty: " + Listed(held),
                "pass recursive=true to remove the directory and everything under it - it stays inside the workspace root, and is refused when the tree holds a file this workspace compiles unless force=true"));
        }

        if (!dryRun)
            Directory.Delete(full);

        return Result.Ok("write_text " + (dryRun ? "dryRun" : "deleted") + "  " + path + "  directory");
    }

    private static string Listed(List<string> held) => held.Count > MaxDirectoryEntries
        ? string.Join(", ", held.GetRange(0, MaxDirectoryEntries)) + " and more it did not list"
        : string.Join(", ", held);

    private const int CandidateCap = 5;
    private const int PreviewLength = 40;

    private static string Candidates(string[] lines, List<int> matched)
    {
        var builder = new StringBuilder();

        foreach (var index in matched.Take(CandidateCap))
        {
            if (builder.Length > 0)
                builder.Append("; ");

            builder.Append(CultureInfo.InvariantCulture, $"line {index + 1}: {Preview(FirstCell(lines[index]))}");
        }

        if (matched.Count > CandidateCap)
            builder.Append(CultureInfo.InvariantCulture, $"; and {matched.Count - CandidateCap} more");

        return builder.ToString();
    }

    private static string Preview(ReadOnlySpan<char> cell) =>
        cell.Length <= PreviewLength ? cell.ToString() : string.Concat(cell[..PreviewLength], "...");

    private static string Disambiguation(string[] lines, List<int> matched, string identifier)
    {
        var longer = Unique(lines, matched, identifier);

        return longer is null
            ? "pass a longer identifier - a row is addressed by a value unique to its first column"
            : string.Create(CultureInfo.InvariantCulture, $"pass row=\"{longer}\", which matches only one of them - a row is addressed by a value unique to its first column");
    }

    private static string? Unique(string[] lines, List<int> matched, string identifier)
    {
        foreach (var index in matched.Take(CandidateCap))
        {
            var token = Token(FirstCell(lines[index]), identifier);

            if (token.Length > identifier.Length && Counted(lines, token) is 1)
                return token.ToString();
        }

        return null;
    }

    private static int Counted(string[] lines, ReadOnlySpan<char> identifier)
    {
        var count = 0;

        foreach (var line in lines)
        {
            if (IsTableRow(line) && !IsDelimiterRow(line) && FirstCell(line).Contains(identifier, StringComparison.Ordinal))
                count++;
        }

        return count;
    }

    private static ReadOnlySpan<char> Token(ReadOnlySpan<char> cell, ReadOnlySpan<char> identifier)
    {
        var at = cell.IndexOf(identifier, StringComparison.Ordinal);

        if (at < 0)
            return default;

        var start = cell[..at].LastIndexOfAnyWhiteSpace() + 1;
        var after = at + identifier.Length;
        var stop = cell[after..].IndexOfAnyWhiteSpace();

        return cell[start..(stop < 0 ? cell.Length : after + stop)];
    }

    private const int MarkdownMapCharacters = 8000;

    private static Result<string>? Mapped(string path, string label, string text, ReadRequest request)
    {
        if (request.Verbose || request.Tail > 0 || request.Range.Start > 0 || request.Range.End > 0 || request.Range.Spans is { Count: > 0 })
            return null;

        if (text.Length < MarkdownMapCharacters || !DocumentOutline.IsMarkdown(Located(label)))
            return null;

        var map = Outline(path, label, text, request with { Headings = true, MaxLevel = 2 });

        return map.IsOk ? Result.Ok(map.Value!.TrimEnd('\n') + "\n" + Steered(text)) : map;
    }

    private static string Steered(string text) => string.Create(
        CultureInfo.InvariantCulture,
        $"the section map replaced {text.Length} characters of markdown - address one with section=\"## Heading\", or pass a line range, tail=, columns= for a table, or verbose=true for the whole text");

    private const int MaxEditContext = 10;
    private const int MaxContextWindow = 200;

    private static string Condensed(ResponseBuilder response, string path, int changed, string before, string after, int context)
    {
        response.Line(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(path.AsSpan())}  changedLines={changed}{SkillBudget.Trailer(path, before, after)}"));

        return Windowed(response, before, after, context);
    }

    private static string Detailed(ResponseBuilder response, string path, string before, string after, bool dryRun, bool verbose, bool escaped)
    {
        var report = UnifiedDiff.Report(path, before, after);

        response.Summary(1, 1, "files changed");

        if (dryRun && !verbose)
            response.Note("dryRun");

        if (escaped)
            response.Note("WARNING the new content carries &lt; or &gt; and no raw '<' - markup written HTML-escaped is not markup; restore the file with write_text ref=HEAD if that was unintended");

        response.Line(report.Text);

        return response.Line(string.Create(CultureInfo.InvariantCulture, $"changedLines={report.ChangedLines}{SkillBudget.Trailer(path, before, after)}")).ToString();
    }

    private static string Windowed(ResponseBuilder response, string before, string after, int context)
    {
        var window = UnifiedDiff.Around(before, after, Math.Clamp(context, 0, MaxEditContext), MaxContextWindow);

        return (window.Length > 0 ? response.Line(window) : response).ToString();
    }

    private static TerseError Collision(int earlier, int later, TextEdit first, TextEdit second) => Errors.Invalid(
        string.Create(
            CultureInfo.InvariantCulture,
            $"edits[{earlier}] and edits[{later}] address the same {Addressed(first)} in the same file with occurrence={first.Occurrence} and occurrence={second.Occurrence}, so once the first has landed the second can no longer address the occurrence you counted"),
        CollisionRemedy(first));

    private static int Shadowed(IReadOnlyList<TextEdit> edits, int index, string defaultPath, string root)
    {
        var anchor = Anchored(edits[index]);

        if (anchor is not { Length: > 0 })
            return -1;

        for (var earlier = 0; earlier < index; earlier++)
        {
            if (Same(edits[earlier], edits[index], anchor, defaultPath, root))
                return earlier;
        }

        return -1;
    }

    public static TerseError? Colliding(IReadOnlyList<TextEdit> edits, string defaultPath, string root)
    {
        for (var index = 1; index < edits.Count; index++)
        {
            var earlier = Shadowed(edits, index, defaultPath, root);

            if (earlier >= 0)
                return Collision(earlier, index, edits[earlier], edits[index]);
        }

        return null;
    }

    public static string Marked(long ticks) => ticks > 0
        ? "stamp=" + new DateTime(ticks, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture)
        : "stamp=UNRESOLVED";

    private static TerseError Unparseable(string ifUnchangedSince) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"ifUnchangedSince='{ifUnchangedSince}' is not a round-trip UTC timestamp"),
        "pass the stamp= value read_text stamp=true returned, e.g. 2026-08-29T18:04:11.1234567Z; a value with no zone is refused rather than read as local time");

    private static TerseError Raced(string path, DateTime expected, DateTime found) => Errors.EditConflict(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{path} was last written at {found.ToString("O", CultureInfo.InvariantCulture)} and ifUnchangedSince names {expected.ToString("O", CultureInfo.InvariantCulture)}, so another writer changed it after you read it"));

    public static TerseError? Moved(LoadedWorkspace workspace, IReadOnlyList<string> paths, string? ifUnchangedSince)
    {
        if (ifUnchangedSince is not { Length: > 0 } stamp)
            return null;

        if (paths.Count is not 1)
            return Spread(paths);

        if (!DateTime.TryParseExact(stamp, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expected)
            || expected.Kind is DateTimeKind.Unspecified)
        {
            return Unparseable(stamp);
        }

        return Later(workspace, paths[0], expected.ToUniversalTime());
    }

    private static TerseError? Later(LoadedWorkspace workspace, string path, DateTime expected)
    {
        var resolved = PathGuard.Resolve(workspace, path);

        if (!resolved.IsOk)
            return null;

        var found = new FileInfo(resolved.Value!);

        return found.Exists && found.LastWriteTimeUtc > expected
            ? Raced(path, expected, found.LastWriteTimeUtc)
            : null;
    }

    private static TerseError Spread(IReadOnlyList<string> paths) => Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"ifUnchangedSince carries ONE file's stamp and this call writes {paths.Count}: {string.Join(", ", paths)}"),
        "pass it on a call that writes a single file - a stamp cannot be checked against a file it was not taken from, and read_text stamp=true returns one per paths= entry");

    private static bool Same(TextEdit earlier, TextEdit later, string anchor, string defaultPath, string root) =>
        string.Equals(Anchored(earlier), anchor, StringComparison.Ordinal)
        && ByText(earlier) == ByText(later)
        && string.Equals(PathGuard.Full(root, earlier.Path ?? defaultPath), PathGuard.Full(root, later.Path ?? defaultPath), StringComparison.OrdinalIgnoreCase)
        && (ByText(later)
            ? Ordinal(earlier) == Ordinal(later)
            : Renumbers(earlier) && (earlier.Occurrence > 0 || later.Occurrence > 0));

    private static EditRequest Forced(EditRequest request, IReadOnlyList<TextEdit> edits)
    {
        if (request.Force)
            return request;

        foreach (var edit in edits)
        {
            if (edit.Force)
                return request with { Force = true };
        }

        return request;
    }

    private static bool ByText(TextEdit edit) => edit.OldText is { Length: > 0 };

    private static string? Anchored(TextEdit edit) => ByText(edit) ? edit.OldText : edit.Section;

    private static bool Renumbers(TextEdit edit) => Headings(edit.NewText) != (edit.Place is { Length: > 0 } ? 0 : 1);

    private static int Headings(string? text) =>
        text is { Length: > 0 } ? DocumentOutline.Headings(text.AsSpan()) : 0;

    public const int MaxLineSpans = 20;

    public readonly record struct LineSpan(int Start, int End)
    {
        public bool Covers(int line) => line >= Math.Max(1, Start) && line <= (End <= 0 ? int.MaxValue : End);
    }

    private static LineSpan? ParseSpan(ReadOnlySpan<char> entry)
    {
        if (entry.IsEmpty)
            return null;

        var dash = entry.IndexOf('-');

        if (dash < 0)
        {
            return int.TryParse(entry, NumberStyles.None, CultureInfo.InvariantCulture, out var single) && single > 0
                ? new LineSpan(single, single)
                : null;
        }

        return int.TryParse(entry[..dash].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var start)
            && int.TryParse(entry[(dash + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var end)
            && start > 0
            && end >= start
                ? new LineSpan(start, end)
                : null;
    }

    public static Result<IReadOnlyList<LineSpan>> ParseSpans(IReadOnlyList<string?> ranges)
    {
        if (ranges.Count > MaxLineSpans)
        {
            return new Result<IReadOnlyList<LineSpan>>(
                null,
                Errors.Invalid(
                    string.Create(CultureInfo.InvariantCulture, $"'ranges' takes at most {MaxLineSpans} entries, and {ranges.Count} were passed"),
                    string.Create(CultureInfo.InvariantCulture, $"send at most {MaxLineSpans} entries, or read the file whole")));
        }

        var spans = new List<LineSpan>(ranges.Count);

        foreach (var entry in ranges)
        {
            if (ParseSpan(entry.AsSpan().Trim()) is not { } span)
            {
                return new Result<IReadOnlyList<LineSpan>>(
                    null,
                    Errors.Invalid(
                        string.Create(CultureInfo.InvariantCulture, $"'ranges' entry '{entry}' is not a line or a line range"),
                        "each entry is a line like 42 or a range like 101-102, 1-based, with the end not before the start"));
            }

            spans.Add(span);
        }

        return new Result<IReadOnlyList<LineSpan>>(spans, null);
    }

    private static int SectionLines(LineRange range, int fileTotal) =>
        Math.Min(range.End <= 0 ? fileTotal : range.End, fileTotal) - Math.Max(1, range.Start) + 1;

    private static async Task<Encoding> PreambleAsync(Encoding? existing, string path, CancellationToken cancellationToken) => existing is null or UTF8Encoding
        ? await EncodedFile.EncodingAsync(path, cancellationToken).ConfigureAwait(false)
        : existing;

    private static string Unchanged(ResponseBuilder response, string path)
    {
        response.Summary(0, 0, "files changed");
        response.Note("no change - the result is identical to what is already there  " + path);

        return response.ToString();
    }

    private static int[] Order(string before, IReadOnlyList<TextEdit> edits)
    {
        var order = new int[edits.Count];

        for (var index = 0; index < order.Length; index++)
            order[index] = index;

        var starts = Starts(before, edits);

        return starts is null ? order : [.. order.OrderByDescending(index => starts[index])];
    }

    private static int[]? Starts(string before, IReadOnlyList<TextEdit> edits)
    {
        var starts = new int[edits.Count];

        for (var index = 0; index < starts.Length; index++)
        {
            if (!ByText(edits[index]) || edits[index].ReplaceAll)
                return null;

            starts[index] = SnippetSearch.Find(before, edits[index].OldText!, Ordinal(edits[index])).Start;
        }

        return starts;
    }

    private const int MaxUnnarrowedSections = 40;
    private const int MaxHeadingLevel = 6;

    private static string Folded(int level, int hidden) => string.Create(
        CultureInfo.InvariantCulture,
        $"maxLevel={level} applied - {hidden} deeper section(s) hidden; pass maxLevel= or verbose=true for every level");

    private static int Fitting(IReadOnlyList<DocumentSection> sections)
    {
        if (sections.Count <= MaxUnnarrowedSections)
            return 0;

        var deepest = 2;

        for (var level = 3; level <= MaxHeadingLevel; level++)
        {
            if (Counted(sections, level) > MaxUnnarrowedSections)
                break;

            deepest = level;
        }

        return Counted(sections, deepest) > 1 ? deepest : 0;
    }

    private static int Counted(IReadOnlyList<DocumentSection> sections, int level)
    {
        var counted = 0;

        foreach (var section in sections)
        {
            if (section.Level <= level)
                counted++;
        }

        return counted;
    }

    private static string Addressed(TextEdit edit) => ByText(edit) ? "oldText" : "section heading";

    private static string CollisionRemedy(TextEdit edit) => ByText(edit)
        ? "give the two entries different occurrence= values - occurrence=1 and occurrence=2 of one anchor do land in a single call - or lengthen each anchor so it is unique"
        : "send the second in its own call - the first entry adds or drops a heading, so the ordinals move under it";

    private static int Ordinal(TextEdit edit) => edit.Occurrence > 0 ? edit.Occurrence : 1;

    private static string WithoutByteOrderMark(string text) => text.StartsWith((char)0xFEFF) ? text[1..] : text;

    private static Result<string> RemovedTree(LoadedWorkspace workspace, string path, string full, bool dryRun, bool force)
    {
        var target = Path.TrimEndingDirectorySeparator(full);

        if (PathBoundary.SameFile(target, Path.TrimEndingDirectorySeparator(workspace.Root)))
        {
            return Result.Fail<string>(Errors.Invalid(
                "'" + path + "' is the workspace root",
                "name a directory INSIDE the workspace; no tool here removes the tree it is serving, and force=true does not change that"));
        }

        if (Repository(target))
        {
            return Result.Fail<string>(Errors.Invalid(
                "'" + path + "' is inside a .git directory",
                "git metadata is never removed through this tool - use git itself"));
        }

        var files = Directory.GetFiles(full, "*", SearchOption.AllDirectories);
        var compiled = Compiled(workspace, files);

        if (compiled.Count > 0 && !force)
        {
            return Result.Fail<string>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'{path}' holds {compiled.Count} file(s) this workspace compiles: {Listed(compiled)}"),
                "delete those documents first, or pass force=true to remove them with the tree"));
        }

        if (!dryRun)
            Directory.Delete(full, recursive: true);

        return Result.Ok(string.Create(
            CultureInfo.InvariantCulture,
            $"write_text {(dryRun ? "dryRun" : "deleted")}  {path}  directory  files={files.Length}"));
    }

    private static List<string> Compiled(LoadedWorkspace workspace, string[] files)
    {
        var compiled = new List<string>();

        foreach (var file in files)
        {
            if (DocumentLookup.Find(workspace, file) is not null)
                compiled.Add(new string(Path.GetFileName(file.AsSpan())));

            if (compiled.Count > MaxDirectoryEntries)
                break;
        }

        return compiled;
    }

    private static Result<string> Every(string before, string oldText, string newText, List<string> notes)
    {
        if (oldText.Length is 0)
            return Result.Fail<string>(Errors.Blank("oldText"));

        var first = SnippetSearch.Find(before, oldText, 1);

        if (first.Occurrences is 0)
            return Result.Fail<string>(NoMatch(before, oldText, first, 0));

        if (first.Elided)
        {
            return Result.Fail<string>(Errors.Invalid(
                "replaceAll=true cannot take an oldText whose ... line stands for other lines",
                "drop replaceAll=true, or write the repeated text out in full"));
        }

        if (first.Occurrences > MaxReplaceAll)
        {
            return Result.Fail<string>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"oldText matches {first.Occurrences} times, past the {MaxReplaceAll} replaceAll=true applies in one pass"),
                "narrow oldText so it matches fewer times, or replace them in scoped batches with occurrence="));
        }

        var ending = LineEndings.Dominant(before);
        var seen = new List<string>();
        var built = new StringBuilder(before.Length + (first.Occurrences * Math.Max(0, newText.Length - oldText.Length)));
        var at = 0;

        for (var index = 1; index <= first.Occurrences; index++)
        {
            var match = SnippetSearch.Find(before, oldText, index);
            var head = Math.Max(at, SplitCarriageReturn(before, match.Start) ? match.Start - 1 : match.Start);

            built.Append(before, at, head - at).Append(LineEndings.Adopt(Repositioned(before, newText, match, oldText, seen), ending));
            at = match.Start + match.Length;
        }

        Noted(notes, seen);

        return Result.Ok(built.Append(before, at, before.Length - at).ToString());
    }

    private static void Noted(List<string> notes, List<string> seen)
    {
        foreach (var note in seen)
        {
            if (!notes.Contains(note, StringComparer.Ordinal))
                notes.Add(note);
        }
    }

    private static async Task<string> ImportedAsync(LoadedWorkspace workspace, string path, string after, EditRequest request, CancellationToken cancellationToken)
    {
        if (request.Usings is not { Count: > 0 } usings || !SourceFile.IsCSharp(path))
            return after;

        var needed = Needed(usings, request, path);

        return needed.All(name => UsingDirectives.IsNamespace(name)) && workspace.Solution.GetDocumentIdsWithFilePath(Path.GetFullPath(Path.Combine(workspace.Root, path))) is [var id, ..] && workspace.Solution.GetDocument(id) is { } document
            ? await UsingDirectives.ImportedTextAsync(document, after, [.. needed], cancellationToken).ConfigureAwait(false)
            : WriteRetry.WithUsings(after, needed);
    }

    private static IReadOnlyList<string> Needed(IReadOnlyList<string> usings, EditRequest request, string path) =>
        request.Unneeded is { } unneeded && unneeded.TryGetValue(path, out var dropped)
            ? [.. usings.Where(name => !dropped.Contains(name))]
            : usings;

    private static PrunedText? Pruned(PendingWrite write) =>
        write.Document is { } document && SourceFile.IsCSharp(write.Path) ? new PrunedText(document, write.Path, write.After) : null;

    private static bool Uncompiled(LoadedWorkspace workspace, string path) =>
        SourceFile.IsCSharp(path)
        && DocumentLookup.Find(workspace, path) is null
        && !SourceFile.Creatable(workspace, Path.GetFullPath(Path.Combine(workspace.Root, path)));

    private static TerseError? Unforced(LoadedWorkspace workspace, IReadOnlyList<FileWrite> files, bool force)
    {
        var guarded = new List<string>();

        foreach (var file in files)
        {
            if (!force && !file.Force && Uncompiled(workspace, file.Path))
                guarded.Add(file.Path);
        }

        return guarded.Count is 0
            ? null
            : Errors.Invalid(
                UnforcedRefusal + string.Join(", ", guarded),
                "pass force=true for the whole batch, or force on each C# entry - files=[{path, content, force: true}] - so the write stays compile-gated the way replace_symbol is");
    }

    private static bool Repository(string full)
    {
        foreach (var segment in full.AsSpan().Split(Path.DirectorySeparatorChar))
        {
            if (full.AsSpan(segment).Trim().Equals(".git", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private const int MaxReplaceAll = 500;

    private readonly record struct BatchEdit(PendingWrite Write, BatchTally Tally, EditRequest Request);

    private readonly record struct BatchTally(List<string> Failed, List<string> Notes, int Applied, int Total, IReadOnlyList<TextEdit> Missed);

    private static string?[] Swallowing(string before, IReadOnlyList<TextEdit> edits)
    {
        var failed = new string?[edits.Count];

        if (edits.Count < 2 || !edits.Any(edit => ByText(edit) && ElidedSearch.Halves(edit.OldText!) is not null))
            return failed;

        SnippetMatch[] matches = [.. edits.Select(edit => ByText(edit) ? SnippetSearch.Find(before, edit.OldText!, Ordinal(edit)) : SectionSpan.Within(before, edit.Section, edit.Place, edit.Occurrence))];

        for (var index = 0; index < matches.Length; index++)
        {
            if (matches[index].Elided && matches.Where((_, other) => other != index).Any(other => Overlaps(matches[index], other)))
                failed[index] = Failed(index + 1, Errors.Invalid("the lines its ... stands for hold the match of another entry", "send it on its own once the others have landed"));
        }

        return failed;
    }

    private static bool Overlaps(SnippetMatch span, SnippetMatch other) =>
        span.Start >= 0 && other.Start >= 0 && other.Start < span.Start + span.Length && span.Start < other.Start + other.Length;

    private static TextEdit[] Unlanded(IReadOnlyList<TextEdit> edits, string?[] failed, int applied) =>
        [.. edits.Where((_, index) => failed[index] is not null).Select(edit => applied > 0 ? HeldEdits.Recounted(edit) : edit)];

    private static (string After, List<string> Failed, int Applied, TextEdit[] Missed) Rewritten(string before, IReadOnlyList<TextEdit> edits, EditRequest request, List<string> notes, bool literal = false)
    {
        var failed = literal ? new string?[edits.Count] : Swallowing(before, edits);
        var after = before;
        var applied = 0;
        int[] order = [.. Order(before, edits).Where(index => failed[index] is null)];

        foreach (var index in order.Concat(order.Where(tried => failed[tried] is not null && Contested(before, edits[tried]))))
        {
            var rewritten = Attempted(after, edits[index], request, notes, literal);

            failed[index] = rewritten.IsOk ? null : Failed(index + 1, rewritten.Error!);
            applied += rewritten.IsOk ? 1 : 0;
            after = rewritten.IsOk ? rewritten.Value! : after;
        }

        return (after, [.. failed.OfType<string>()], applied, Unlanded(edits, failed, applied));
    }

    private static void Gateable(PendingWrite candidate, List<PendingWrite> pending)
    {
        var compiled = candidate is { Document: not null, IsNew: false } or { Document: not null, Before.Length: 0 };

        if (compiled && !string.Equals(candidate.Before, candidate.After, StringComparison.Ordinal))
            pending.Add(candidate);
    }

    private static async Task<Result<string>?> CompileGatedAsync(LoadedWorkspace workspace, List<PendingWrite> pending, EditRequest request, CancellationToken cancellationToken) =>
        await CompileGatedAsync(workspace, pending, [], request, cancellationToken).ConfigureAwait(false);

    private static async Task<Result<string>?> CompileGatedAsync(LoadedWorkspace workspace, List<PendingWrite> pending, List<PendingWrite> markup, EditRequest request, CancellationToken cancellationToken) =>
        request is { AllowErrors: true, DryRun: true } || pending.Count is 0
            ? null
            : await LandedWrites.GuardedAsync(
                workspace.Root,
                [.. pending.Select(write => new FileWrite(write.Path, write.After))],
                request.DryRun,
                () => GatedEditsAsync(workspace, [.. pending, .. markup], request, cancellationToken),
                cancellationToken).ConfigureAwait(false);

    private static Result<string> Annotated(Result<string> gated, IReadOnlyList<string> notes, string before, string after, int context)
    {
        if (!gated.IsOk || (notes.Count is 0 && context is 0))
            return gated;

        List<string> lines = [gated.Value!, .. notes];
        var window = context is 0 ? string.Empty : UnifiedDiff.Around(before, after, Math.Clamp(context, 0, MaxEditContext), MaxContextWindow);

        if (window.Length > 0)
            lines.Add(window);

        return Result.Ok(string.Join('\n', lines));
    }

    private static async Task<Result<string>> StoredBatchAsync(
        LoadedWorkspace workspace,
        Result<BatchEdit> rewrite,
        List<PendingWrite> gatedWrites,
        bool qualified,
        CancellationToken cancellationToken)
    {
        if (!rewrite.IsOk)
            return Result.Fail<string>(rewrite.Error!);

        var (write, tally, request) = rewrite.Value;

        if (gatedWrites.Exists(entry => string.Equals(entry.Full, write.Full, StringComparison.Ordinal)))
            return Result.Ok(GatedTally(Label(workspace, write, qualified), tally, request));

        if (tally.Applied > 0 && !request.DryRun && await UnpairedAsync(workspace, write with { Gated = gatedWrites.Count > 0 }, cancellationToken).ConfigureAwait(false) is { } overtaken)
            return Result.Fail<string>(overtaken);

        return Result.Ok(BatchResponse(write.Path, Label(workspace, write, qualified), write.Before, write.After, tally.Failed, tally.Notes, tally.Applied, tally.Total, request));
    }

    private static async Task<BatchAnswer> AnsweredAsync(
        LoadedWorkspace workspace,
        List<(string Path, Result<BatchEdit> Rewrite)> rewrites,
        List<PendingWrite> gatedWrites,
        Result<string>? gated,
        CancellationToken cancellationToken)
    {
        List<string> applied = gated is { } verdict ? [verdict.Value!] : [];
        List<string> refused = [];
        List<string> failures = [];
        List<BatchTally> tallies = [with(rewrites.Count)];

        foreach (var (path, rewrite) in rewrites)
        {
            var stored = await StoredBatchAsync(workspace, rewrite, gatedWrites, SharesFileName(rewrites, path), cancellationToken).ConfigureAwait(false);

            Sort(stored, path, applied, refused, failures);
            tallies.AddRange(stored.IsOk ? [rewrite.Value.Tally] : []);
        }

        string[] landed = [.. applied.Where(static line => line.Length > 0)];

        return new BatchAnswer(
            string.Join('\n', landed is [] ? failures : landed.Concat(refused)),
            tallies.Sum(static tally => tally.Applied),
            [.. tallies.SelectMany(static tally => tally.Missed)]);
    }

    private static bool SharesFileName(List<(string Path, Result<BatchEdit> Rewrite)> rewrites, string path)
    {
        var name = Path.GetFileName(path.AsSpan());
        var count = 0;

        foreach (var (other, _) in rewrites)
        {
            if (Path.GetFileName(other.AsSpan()).Equals(name, StringComparison.OrdinalIgnoreCase) && ++count > 1)
                return true;
        }

        return false;
    }

    private static ReadOnlySpan<char> Label(LoadedWorkspace workspace, PendingWrite write, bool qualified) =>
        qualified ? PositionFormat.Relative(workspace.Root, write.Full) : Path.GetFileName(write.Path.AsSpan());

    private static string GatedTally(ReadOnlySpan<char> label, BatchTally tally, EditRequest request)
    {
        if (tally.Failed.Count is 0 && tally.Notes.Count is 0)
            return string.Empty;

        var response = new ResponseBuilder("edit_text", request.DryRun ? "dryRun" : "applied").Verbose(request.Verbose);

        response.Line(string.Create(CultureInfo.InvariantCulture, $"{label}  edits={tally.Applied}/{tally.Total}"));

        foreach (var note in tally.Notes)
            response.Note(note);

        foreach (var failure in tally.Failed)
            response.Note(failure);

        return response.ToString();
    }

    private static string Widened(string before, SnippetMatch match, string oldText, bool shifted)
    {
        var line = before.AsSpan(0, match.Start).Count('\n') + 1;
        var anchor = SnippetSearch.Lead(oldText).Length;
        var columns = match.Indent?.Length ?? 0;

        return shifted
            ? string.Create(CultureInfo.InvariantCulture, $"NOTE oldText started inside the indentation of line {line} (the file indents it {anchor + columns} column(s), oldText {anchor}), so the match was widened to the whole line and newText re-indented by {columns} column(s)")
            : string.Create(CultureInfo.InvariantCulture, $"NOTE oldText started inside the indentation of line {line} (the file indents it {anchor + columns} column(s), oldText {anchor}), so the match was widened to the whole line; newText already carried the file's depth and landed as sent");
    }

    public static async Task<Result<string>> WriteUnboundAsync(string path, string content, bool dryRun, bool force, bool verbose, bool allowPolicy, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);

        if (!force)
            return Result.Fail<string>(Errors.OutsideWrite(full));

        var (before, after, ending) = await UnboundAsync(full, content, cancellationToken).ConfigureAwait(false);
        var policy = await PolicedAsync(null, [new PolicySource(full, before, after)], dryRun, allowPolicy, cancellationToken).ConfigureAwait(false);

        if (!policy.IsOk)
            return Result.Fail<string>(policy.Error!);

        if (!dryRun && !string.Equals(before, after, StringComparison.Ordinal))
            await AtomicWrite.TextAsync(full, after, cancellationToken).ConfigureAwait(false);

        return Result.Ok(Policed(policy.Value!, dryRun, DroppedDeclarations.Warned(Shown(new PendingWrite(full, full, before, after, null, false), default(TextWrite) with { DryRun = dryRun, Verbose = verbose }, inside: false), ending)));
    }

    private static async Task<(string Before, string After, string? Ending)> UnboundAsync(string full, string content, CancellationToken cancellationToken)
    {
        var exists = File.Exists(full);
        var before = exists ? await EncodedFile.TextAsync(full, cancellationToken).ConfigureAwait(false) : string.Empty;
        var adopted = LineEndings.Adopt(content, LineEndings.Dominant(exists ? before : content));
        var (after, ending) = await FileEnding.KeptAsync(full, exists, before, adopted, cancellationToken).ConfigureAwait(false);

        return (before, after, ending);
    }

    private static System.Collections.Immutable.ImmutableArray<Microsoft.CodeAnalysis.DocumentId> LinkedIds(Microsoft.CodeAnalysis.Solution solution, Microsoft.CodeAnalysis.DocumentId id) =>
        solution.GetDocumentIdsWithFilePath(solution.GetDocument(id)!.FilePath);

    private static Microsoft.CodeAnalysis.Solution WithLinkedText(Microsoft.CodeAnalysis.Solution solution, Microsoft.CodeAnalysis.DocumentId id, SourceText text)
    {
        foreach (var linked in LinkedIds(solution, id))
            solution = solution.WithDocumentText(linked, text, Microsoft.CodeAnalysis.PreservationMode.PreserveIdentity);

        return solution;
    }

    private static List<Microsoft.CodeAnalysis.ProjectId> Twins(Microsoft.CodeAnalysis.Solution solution, Microsoft.CodeAnalysis.ProjectId id)
    {
        var path = solution.GetProject(id)?.FilePath;

        return path is null
            ? [id]
            : [.. solution.Projects.Where(project => PathBoundary.Comparer.Equals(project.FilePath, path)).Select(project => project.Id)];
    }

    private static Microsoft.CodeAnalysis.Solution AddedToTwins(Microsoft.CodeAnalysis.Solution solution, Microsoft.CodeAnalysis.DocumentId id, string full, SourceText text)
    {
        foreach (var twin in Twins(solution, id.ProjectId))
            solution = DocumentPlacement.Add(solution, twin == id.ProjectId ? id : Microsoft.CodeAnalysis.DocumentId.CreateNewId(twin), full, text);

        return solution;
    }

    private static Result<string> SourceEdited(string path, string before, string moved, IReadOnlyList<TextEdit> edits, EditRequest request)
    {
        if (edits.Count is 0)
            return Result.Ok(moved);

        var (after, failed, _, _) = Rewritten(moved, edits, request, []);

        if (failed.Count is 0)
            return Result.Ok(after);

        return Result.Fail<string>(RemovedAnchor(before, moved, edits) is { } removed
            ? Errors.Invalid(string.Create(CultureInfo.InvariantCulture, $"the edits entry anchored on '{removed}' targets text the row move removes from '{path}', so nothing was moved"), "fold the change into that row's newText=, or anchor the entry on text the move leaves in place")
            : Errors.Invalid(string.Create(CultureInfo.InvariantCulture, $"an edits entry on '{path}' did not apply to the text the row move leaves, so nothing was moved: {string.Join("; ", failed)}"), "anchor every edits entry on that file on text outside the moved rows"));
    }

    private static string? RemovedAnchor(string before, string moved, IReadOnlyList<TextEdit> edits)
    {
        foreach (var edit in edits)
        {
            if (edit.OldText is { Length: > 0 } anchor && before.Contains(anchor, StringComparison.Ordinal) && !moved.Contains(anchor, StringComparison.Ordinal))
                return anchor;
        }

        return null;
    }

    private static readonly string CeilingNote = string.Create(
        CultureInfo.InvariantCulture,
        $"maxChars stops at {MaxResponseCharacters}: a client saves a longer answer to a file it cannot read inline, so continue from next: instead of raising it");

    private static string Resumed(LineSelection selection, LineRange range) => range.Spans is { Count: > 0 } spans
        ? string.Create(CultureInfo.InvariantCulture, $"next: ranges={Remaining(spans, selection.NextLine)} (total={selection.TotalLines})")
        : string.Create(CultureInfo.InvariantCulture, $"next: startLine={selection.NextLine} (total={selection.TotalLines})");

    private static string Remaining(IReadOnlyList<LineSpan> spans, int next)
    {
        var builder = new StringBuilder("[");

        foreach (var span in spans)
        {
            if (span.End < next)
                continue;

            var start = Math.Max(span.Start, next);

            builder.Append(builder.Length > 1 ? ", \"" : "\"").Append(start.ToString(CultureInfo.InvariantCulture));

            if (span.End > start)
                builder.Append('-').Append(span.End.ToString(CultureInfo.InvariantCulture));

            builder.Append('"');
        }

        return builder.Append(']').ToString();
    }

    private static void AppendOutlineSteer(ResponseBuilder response, string path)
    {
        if (SourceFile.IsCSharp(Located(path)))
            response.Note(string.Create(CultureInfo.InvariantCulture, $"outline: get_file_outline path={Located(path)}"));

        if (DocumentOutline.IsMarkdown(Located(path)))
        {
            response.Note(string.Create(
                CultureInfo.InvariantCulture,
                $"outline: read_text path={Located(path)} headings=true, then section=\"## Heading\" - paging costs one call per page, the heading map costs one"));
        }
    }

    internal static string Tallied(List<string> rendered, int refused, int total)
    {
        var lines = rendered.FindAll(line => line.Length > 0);

        if (refused > 0)
            lines.Insert(0, string.Create(CultureInfo.InvariantCulture, $"{total - refused} of {total} written - {refused} refused"));

        return string.Join('\n', lines);
    }

    private static string[] Inserted(string[] added, string? created, string? place) =>
        created is not null ? ["", created, "", .. added]
        : place is Append && added is [var first, ..] && DocumentOutline.IsHeading(first) ? ["", .. added]
        : added;

    private static SnippetMatch Picked(string before, string oldText, int occurrence)
    {
        var match = SnippetSearch.Find(before, oldText, occurrence > 0 ? occurrence : 1);

        return occurrence is 0 && match.Occurrences > 1 && SnippetSearch.AtOwnIndent(before, oldText) is { IsUnique: true } own ? own : match;
    }

    public sealed record BatchAnswer(string Text, int Landed, IReadOnlyList<TextEdit> Missed);

    private static async Task<(List<(string Path, Result<BatchEdit> Rewrite)> Rewrites, List<PendingWrite> Pending)> PrunedRewritesAsync(
        LoadedWorkspace workspace,
        IReadOnlyList<TextEditGroup> groups,
        EditRequest request,
        CancellationToken cancellationToken)
    {
        var first = await RewritesAsync(workspace, groups, request, cancellationToken).ConfigureAwait(false);

        return groups.Count > 1 && await UnneededAsync(workspace, first.Pending, request, cancellationToken).ConfigureAwait(false) is { Count: > 0 } unneeded
            ? await RewritesAsync(workspace, groups, request with { Unneeded = unneeded }, cancellationToken).ConfigureAwait(false)
            : first;
    }

    private static string? CreatedText(LoadedWorkspace workspace, TextEditGroup group) =>
        group.Edits is [var edit] && Creates(edit) && Absent(workspace, group.Path) ? edit.NewText : null;

    private static bool Creates(TextEdit edit) =>
        edit is { NewText.Length: > 0, OldText: null or "", Section: null or "", Place: null or "", Occurrence: 0, ReplaceAll: false };

    private static bool Absent(LoadedWorkspace workspace, string path) =>
        PathGuard.Resolve(workspace, path) is { IsOk: true, Value: { } full } && !Path.Exists(full);

    private static async Task<Result<BatchEdit>> CreatedAsync(LoadedWorkspace workspace, string path, string content, EditRequest request, CancellationToken cancellationToken)
    {
        var prepared = await PreparedAsync(workspace, new FileWrite(path, content), request.Force, cancellationToken).ConfigureAwait(false);

        if (!prepared.IsOk)
            return Result.Fail<BatchEdit>(prepared.Error!);

        var write = prepared.Value;
        var after = await ImportedAsync(workspace, path, write.After, request, cancellationToken).ConfigureAwait(false);
        List<string> notes = write.Ending is { } ending ? [ending] : [];

        return Result.Ok(new BatchEdit(write with { After = after }, new BatchTally([], notes, Applied: 1, Total: 1, []), request));
    }

    private static Microsoft.CodeAnalysis.Solution WithCreated(Microsoft.CodeAnalysis.Solution solution, List<PendingWrite> pending) =>
        pending.Where(entry => entry.IsNew).Aggregate(solution, (current, entry) => AddedToTwins(current, entry.Document!, entry.Full, SourceText.From(entry.After, AtomicWrite.EncodingOf(entry.Full))));

    private static async Task<Result<string>> GatedEditsAsync(LoadedWorkspace workspace, List<PendingWrite> pending, EditRequest request, CancellationToken cancellationToken) =>
        await GateManyAsync(workspace, pending, new EditOptions("edit_text", request.DryRun, request.AllowErrors, request.Verbose, AllowPolicy: request.AllowPolicy), cancellationToken).ConfigureAwait(false) ?? Result.Ok(string.Empty);

    private static bool Contested(string before, TextEdit edit) =>
        edit is { OldText: { Length: > 0 } anchor, Occurrence: 0, ReplaceAll: false } && SnippetSearch.Find(before, anchor, 1).Occurrences > 1;

    private static Result<string> Attempted(string after, TextEdit edit, EditRequest request, List<string> notes, bool literal)
    {
        if (edit.NewText is null)
            return Result.Fail<string>(Errors.Blank("newText"));

        return ElidedSearch.Stub(after, literal ? edit.OldText : null, edit.Occurrence) is { } stub
            ? Result.Fail<string>(stub)
            : Rewrite(after, Requested(edit, request), notes);
    }
}
