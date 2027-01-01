using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Formatting;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Options;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public static class FormatService
{
    public static async Task<Result<string>> RunAsync(
        LoadedWorkspace workspace,
        FixScope scope,
        FixRequest request,
        EditOptions options,
        CancellationToken cancellationToken)
    {
        var scoped = Scoped(workspace, scope);
        var documents = Handwritten(workspace, scoped);

        if (documents.Length is 0)
            return Unscoped(scope, scoped.Length);

        if (request.Mode is FixMode.Ci)
            return await CiAsync(workspace, documents, request, options, cancellationToken).ConfigureAwait(false);

        var outcome = request.AppliesCodeFixes
            ? await CodeFixService.ApplyAsync(workspace.Solution, documents, request with { Touched = scope.Touched }, cancellationToken).ConfigureAwait(false)
            : new FixOutcome(workspace.Solution, []);

        if (request.Mode is FixMode.Style or FixMode.All)
            outcome = outcome with { Solution = await SortedImports.InAsync(outcome.Solution, documents, cancellationToken).ConfigureAwait(false) };

        var updated = request.Reformats
            ? await RewriteAsync(outcome.Solution, documents, Rewriter(request, scope.Touched), cancellationToken).ConfigureAwait(false)
            : outcome.Solution;

        if (request.Verify)
            return Result.Ok(await VerifyAsync(workspace, outcome.Solution, updated, documents, options.Tool, outcome, request, cancellationToken).ConfigureAwait(false));

        var reformatted = request.Reformats
            && await RewroteAsync(outcome.Solution, updated, documents, cancellationToken).ConfigureAwait(false);

        var ungoverned = await UngovernedAsync(workspace, documents, reformatted, cancellationToken).ConfigureAwait(false);
        var applied = await EditGate.ApplyAsync(workspace, updated, documents, options, cancellationToken).ConfigureAwait(false);

        return Annotated(applied, outcome.Unfixed, ungoverned);
    }

    private static Func<Document, CancellationToken, Task<Document>> Rewriter(FixRequest request, TouchedLines? touched) =>
            request.CleansUsings
                ? (document, cancellationToken) => CleanDocumentAsync(document, touched, cancellationToken)
                : (document, cancellationToken) => FormatOnlyAsync(document, touched, cancellationToken);

    private static Result<string> Annotated(Result<string> applied, IReadOnlyList<string> unfixed, string? note = null)
    {
        if (!applied.IsOk || (unfixed.Count is 0 && note is not { Length: > 0 }))
            return applied;

        var text = new StringBuilder(applied.Value);

        foreach (var line in unfixed)
            text.Append('\n').Append(line);

        if (note is { Length: > 0 })
            text.Append('\n').Append(note);

        return Result.Ok(text.ToString());
    }

    private static async Task<Solution> RewriteAsync(
        Solution solution,
        IReadOnlyList<DocumentId> documents,
        Func<Document, CancellationToken, Task<Document>> rewrite,
        CancellationToken cancellationToken)
    {
        var updated = solution;

        foreach (var id in documents)
            updated = await ApplyAsync(updated, id, rewrite, cancellationToken).ConfigureAwait(false);

        return updated;
    }

    private static async Task<string> VerifyAsync(
        LoadedWorkspace workspace,
        Solution fixedUp,
        Solution updated,
        IReadOnlyList<DocumentId> documents,
        string tool,
        FixOutcome outcome,
        FixRequest request,
        CancellationToken cancellationToken)
    {
        var changed = await ChangedAsync(workspace, fixedUp, updated, documents, cancellationToken).ConfigureAwait(false);

        if (changed.Length is 0 && outcome.Unfixed.Count is 0)
            return "clean";

        var note = RunsTheFormatterCiDoesNot(request, changed)
            ? "this mode also runs the whitespace formatter, which the CI format step does not - the byte-equivalent CI pair is cleanup verify=true fix=ci"
            : null;

        return Verdict(tool, changed, outcome.Unfixed, note);
    }
    private static async Task<VerifiedFile[]> ChangedAsync(
        LoadedWorkspace workspace,
        Solution fixedUp,
        Solution updated,
        IReadOnlyList<DocumentId> documents,
        CancellationToken cancellationToken)
    {
        var changed = new List<VerifiedFile>();

        foreach (var id in documents)
        {
            if (!await DiffersAsync(workspace.Solution, updated, id, cancellationToken).ConfigureAwait(false))
                continue;

            var byFixers = await DiffersAsync(workspace.Solution, fixedUp, id, cancellationToken).ConfigureAwait(false);
            var byFormatter = await DiffersAsync(fixedUp, updated, id, cancellationToken).ConfigureAwait(false);

            changed.Add(new VerifiedFile(
                PositionFormat.Relative(workspace.Root, updated.GetDocument(id)?.FilePath),
                ChangedBy(byFixers, byFormatter)));
        }

        changed.Sort((left, right) => string.CompareOrdinal(left.Path, right.Path));

        return [.. changed];
    }

    private static async Task<bool> DiffersAsync(
        Solution before,
        Solution after,
        DocumentId id,
        CancellationToken cancellationToken)
    {
        var original = before.GetDocument(id);
        var updated = after.GetDocument(id);

        if (original is null || updated is null)
            return false;

        var originalText = await original.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var updatedText = await updated.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return !originalText.ContentEquals(updatedText);
    }

    private static async Task<Solution> ApplyAsync(
        Solution solution,
        DocumentId id,
        Func<Document, CancellationToken, Task<Document>> rewrite,
        CancellationToken cancellationToken)
    {
        var document = solution.GetDocument(id);

        if (document is null)
            return solution;

        var rewritten = await rewrite(document, cancellationToken).ConfigureAwait(false);
        var root = await rewritten.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        return root is null ? solution : solution.WithDocumentSyntaxRoot(id, root);
    }

    internal static async Task<Document> FormatOnlyAsync(Document document, TouchedLines? touched, CancellationToken cancellationToken)
    {
        var spans = await TouchedSpansAsync(document, touched, cancellationToken).ConfigureAwait(false);

        return spans switch
        {
            null => await FormattedAsync(document, cancellationToken).ConfigureAwait(false),
            [] => document,
            _ => await ConfinedAsync(document, spans, cancellationToken).ConfigureAwait(false),
        };
    }

    private static async Task<OptionSet> OptionsAsync(Document document, CancellationToken cancellationToken) =>
            Applied(
                await document.GetOptionsAsync(cancellationToken).ConfigureAwait(false),
                await ConventionAsync(document, cancellationToken).ConfigureAwait(false));

    private static TextSpan[] Shifted(IReadOnlyList<TextSpan> spans, TextChange[] kept)
    {
        var shifted = new TextSpan[spans.Count];

        for (var index = 0; index < spans.Count; index++)
            shifted[index] = Shift(spans[index], kept);

        return shifted;
    }

    private static TextSpan Shift(TextSpan span, TextChange[] kept)
    {
        var (start, end) = (span.Start, span.End);

        foreach (var change in kept)
        {
            var delta = (change.NewText?.Length ?? 0) - change.Span.Length;

            if (Holds(span, change.Span))
                end += delta;
            else if (change.Span.End <= span.Start)
                (start, end) = (start + delta, end + delta);
        }

        return TextSpan.FromBounds(start, end);
    }

    private static async Task<IReadOnlyList<TextSpan>?> TouchedSpansAsync(Document document, TouchedLines? touched, CancellationToken cancellationToken) =>
            touched is null || document.FilePath is not { Length: > 0 } path
                ? null
                : touched.Spans(path, await document.GetTextAsync(cancellationToken).ConfigureAwait(false));

    private static async Task<Document> FormattedAsync(Document document, CancellationToken cancellationToken)
    {
        var formatted = await Formatter.FormatAsync(document, await OptionsAsync(document, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

        return await CollapsedAsync(formatted, null, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<DotSettingsConvention> ConventionAsync(Document document, CancellationToken cancellationToken) =>
            await GovernedAsync(document, cancellationToken).ConfigureAwait(false)
                ? default
                : await DotSettingsFormat.FoundAsync(document.FilePath, cancellationToken).ConfigureAwait(false);

    private static async Task<Document> ConfinedAsync(Document document, IReadOnlyList<TextSpan> spans, CancellationToken cancellationToken)
    {
        if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            return document;

        var options = await OptionsAsync(document, cancellationToken).ConfigureAwait(false);
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        var kept = Formatter.GetFormattedTextChanges(root, document.Project.Solution.Workspace, options, cancellationToken)
            .Select(change => Minimal(change, text))
            .Where(change => Contained(change.Span, spans))
            .ToArray();

        return await CollapsedAsync(document.WithText(text.WithChanges(kept)), Shifted(spans, kept), cancellationToken).ConfigureAwait(false);
    }

    private static bool Contained(TextSpan change, IReadOnlyList<TextSpan> spans)
    {
        foreach (var touched in spans)
        {
            if (Holds(touched, change))
                return true;
        }

        return false;
    }

    private static async Task<Document> CleanDocumentAsync(Document document, TouchedLines? touched, CancellationToken cancellationToken) =>
            touched is null
                ? await FormatOnlyAsync(await RemoveUnusedUsingsAsync(document, null, cancellationToken).ConfigureAwait(false), null, cancellationToken).ConfigureAwait(false)
                : await RemoveUnusedUsingsAsync(await FormatOnlyAsync(document, touched, cancellationToken).ConfigureAwait(false), touched, cancellationToken).ConfigureAwait(false);

    public static async Task<Document> RemoveUnusedUsingsAsync(Document document, TouchedLines? touched, CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        if (model is null || root is null)
            return document;

        var unnecessary = await LinkedUsings.UnneededAsync(document, UnnecessaryUsings(model, root, touched, cancellationToken), cancellationToken).ConfigureAwait(false);

        return unnecessary.Length is 0
            ? document
            : document.WithSyntaxRoot(HeaderKept(root, root.RemoveNodes(unnecessary, SyntaxRemoveOptions.KeepNoTrivia)!, unnecessary));
    }

    internal static UsingDirectiveSyntax[] UnnecessaryUsings(SemanticModel model, SyntaxNode root, TouchedLines? touched, CancellationToken cancellationToken) =>
        [.. model
            .GetDiagnostics(cancellationToken: cancellationToken)
            .Where(diagnostic => diagnostic.Id is "CS8019" && (touched is null || touched.Covers(diagnostic)))
            .Select(diagnostic => root.FindNode(diagnostic.Location.SourceSpan))
            .OfType<UsingDirectiveSyntax>()];

    private const string Untouched = "0 files changed - no document in scope differs from the baseRef";

    private const string GeneratedOnly = "0 files changed - every document in scope is generated code, which format and cleanup never rewrite; analyze still reports on it";

    private static DocumentId[] Handwritten(LoadedWorkspace workspace, DocumentId[] documents) =>
        [.. documents.Where(id => !GeneratedCode.IsGenerated(workspace.Root, workspace.Solution.GetDocument(id)?.FilePath))];

    private static Result<string> Unscoped(FixScope scope, int generated) => generated > 0
        ? Result.Ok(GeneratedOnly)
        : scope.Touched is null ? Result.Fail<string>(Empty(scope)) : Result.Ok(Untouched);

    private static DocumentId[] Scoped(LoadedWorkspace workspace, FixScope scope)
    {
        var documents = DocumentScope.Select(workspace, scope.Path, scope.ChangedOnly);

        return scope.Touched is not { } touched
            ? documents
            : [.. documents.Where(id => touched.Touches(workspace.Solution.GetDocument(id)?.FilePath))];
    }

    private static TerseError Empty(FixScope scope) => scope.ChangedOnly
        ? Errors.Invalid(
            "no document under that scope was modified since this workspace started tracking changes",
            "drop changed=true to sweep the whole scope, or pass path= to name the files yourself")
        : Errors.DocumentNotFound(scope.Path ?? "solution");

    private sealed record VerifiedFile(string Path, string ChangedBy);

    private static string ChangedBy(bool byFixers, bool byFormatter) => (byFixers, byFormatter) switch
    {
        (true, true) => "fixers+whitespace",
        (true, false) => "fixers",
        _ => "whitespace",
    };

    private static bool RunsTheFormatterCiDoesNot(FixRequest request, VerifiedFile[] changed) =>
        request.Reformats
        && Array.Exists(changed, file => file.ChangedBy is "whitespace" or "fixers+whitespace");

    private static async Task<Document> CollapsedAsync(Document document, IReadOnlyList<TextSpan>? scope, CancellationToken cancellationToken)
    {
        if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            return document;

        var collapsed = new BlankLineCollapser(scope).Visit(root);

        return collapsed is null || collapsed == root ? document : document.WithSyntaxRoot(collapsed);
    }

    private sealed class BlankLineCollapser(IReadOnlyList<TextSpan>? scope) : CSharpSyntaxRewriter
    {
        public override SyntaxToken VisitToken(SyntaxToken token) =>
            token.HasLeadingTrivia && InScope(token.LeadingTrivia.Span) ? token.WithLeadingTrivia(Collapsed(token.LeadingTrivia)) : token;

        private bool InScope(TextSpan trivia) => scope is null || Contained(trivia, scope);

        private static SyntaxTriviaList Collapsed(SyntaxTriviaList trivia)
        {
            var kept = new List<SyntaxTrivia>(trivia.Count);
            var seen = 0;
            var allowed = 1;

            foreach (var item in trivia)
            {
                if (!Drops(item, ref seen, ref allowed))
                    kept.Add(item);
            }

            return kept.Count == trivia.Count ? trivia : SyntaxFactory.TriviaList(kept);
        }

        private static bool Drops(SyntaxTrivia item, ref int seen, ref int allowed)
        {
            if (item.IsKind(SyntaxKind.WhitespaceTrivia))
                return false;

            if (!item.IsKind(SyntaxKind.EndOfLineTrivia))
            {
                seen = 0;
                allowed = 2;

                return false;
            }

            return ++seen > allowed;
        }
    }

    private static async Task<Result<string>> CiAsync(
        LoadedWorkspace workspace,
        IReadOnlyList<DocumentId> documents,
        FixRequest request,
        EditOptions options,
        CancellationToken cancellationToken)
    {
        var styled = await CodeFixService.ApplyAsync(workspace.Solution, documents, request with { Mode = FixMode.Style }, cancellationToken).ConfigureAwait(false);

        styled = styled with { Solution = await SortedImports.InAsync(styled.Solution, documents, cancellationToken).ConfigureAwait(false) };

        var fixedUp = await CodeFixService.ApplyAsync(styled.Solution, documents, request with { Mode = FixMode.Analyzers }, cancellationToken).ConfigureAwait(false);
        string[] unfixed = [.. styled.Unfixed, .. fixedUp.Unfixed];

        if (request.Verify)
            return Result.Ok(await CiVerifiedAsync(workspace, styled.Solution, fixedUp.Solution, documents, options.Tool, unfixed, cancellationToken).ConfigureAwait(false));

        var applied = await EditGate.ApplyAsync(workspace, fixedUp.Solution, documents, options, cancellationToken).ConfigureAwait(false);

        return Annotated(applied, unfixed);
    }

    private static async Task<string> CiVerifiedAsync(
        LoadedWorkspace workspace,
        Solution styled,
        Solution fixedUp,
        IReadOnlyList<DocumentId> documents,
        string tool,
        string[] unfixed,
        CancellationToken cancellationToken)
    {
        var changed = await CiChangedAsync(workspace, styled, fixedUp, documents, cancellationToken).ConfigureAwait(false);

        return changed.Length is 0 && unfixed.Length is 0 ? "clean" : Verdict(tool, changed, unfixed, null);
    }

    private static async Task<VerifiedFile[]> CiChangedAsync(
        LoadedWorkspace workspace,
        Solution styled,
        Solution fixedUp,
        IReadOnlyList<DocumentId> documents,
        CancellationToken cancellationToken)
    {
        var changed = new List<VerifiedFile>(documents.Count);

        foreach (var id in documents)
        {
            if (await CiFileAsync(workspace, styled, fixedUp, id, cancellationToken).ConfigureAwait(false) is { } file)
                changed.Add(file);
        }

        changed.Sort((left, right) => string.CompareOrdinal(left.Path, right.Path));

        return [.. changed];
    }

    private static async Task<VerifiedFile?> CiFileAsync(
        LoadedWorkspace workspace,
        Solution styled,
        Solution fixedUp,
        DocumentId id,
        CancellationToken cancellationToken)
    {
        if (!await DiffersAsync(workspace.Solution, fixedUp, id, cancellationToken).ConfigureAwait(false))
            return null;

        var byStyle = await DiffersAsync(workspace.Solution, styled, id, cancellationToken).ConfigureAwait(false);
        var byAnalyzers = await DiffersAsync(styled, fixedUp, id, cancellationToken).ConfigureAwait(false);

        return new VerifiedFile(
            PositionFormat.Relative(workspace.Root, fixedUp.GetDocument(id)?.FilePath),
            CiChangedBy(byStyle, byAnalyzers));
    }

    private static string CiChangedBy(bool byStyle, bool byAnalyzers) => (byStyle, byAnalyzers) switch
    {
        (true, true) => "style+analyzers",
        (true, false) => "style",
        _ => "analyzers",
    };

    private static string Verdict(string tool, VerifiedFile[] changed, IReadOnlyList<string> unfixed, string? note)
    {
        var response = new ResponseBuilder(tool, "verify");

        response.Summary(changed.Length, changed.Length, "files would change");

        if (changed.Length > 0)
            response.Note(string.Create(CultureInfo.InvariantCulture, $"VERIFY_FAILED {changed.Length} file(s) would change"));
        else if (unfixed.Any(CodeFixService.FailsTheFormatStep))
            response.Note("VERIFY_FAILED no file would change, but dotnet format --verify-no-changes fails on each UNFIXED line below: its rule has a fixer, which offers nothing here");

        if (note is not null)
            response.Note(note);

        foreach (var file in changed)
            response.Line(file.Path + "  " + file.ChangedBy);

        foreach (var line in unfixed)
            response.Note(line);

        return response.ToString();
    }

    private static async Task<bool> RewroteAsync(
        Solution before,
        Solution after,
        DocumentId[] documents,
        CancellationToken cancellationToken)
    {
        foreach (var id in documents)
        {
            if (await DiffersAsync(before, after, id, cancellationToken).ConfigureAwait(false))
                return true;
        }

        return false;
    }

    private static async Task<string?> UngovernedAsync(
        LoadedWorkspace workspace,
        DocumentId[] documents,
        bool reformatted,
        CancellationToken cancellationToken)
    {
        if (!reformatted)
            return null;

        var probed = false;

        foreach (var id in documents.DistinctBy(document => document.ProjectId))
        {
            if (workspace.Solution.GetDocument(id) is not { } document)
                continue;

            probed = true;

            if (await GovernedAsync(document, cancellationToken).ConfigureAwait(false))
                return null;

            if (await DotSettingsFormat.FoundAsync(document.FilePath, cancellationToken).ConfigureAwait(false) is { Path.Length: > 0 } convention && (convention.Governs || convention.SpaceAfterCast is not null))
                return Followed(convention);
        }

        return probed ? Ungoverned : null;
    }

    private static async Task<bool> GovernedAsync(Document document, CancellationToken cancellationToken)
    {
        var tree = await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false);

        return tree is not null
            && document.Project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GetOptions(tree).TryGetValue("indent_style", out _);
    }

    private const string Ungoverned = "NOTE no .editorconfig at or above these files sets indent_style, so whitespace followed Roslyn's own defaults - which may differ from this repository's convention; no ReSharper .sln.DotSettings beside them sets indentation or cast spacing";

    internal static OptionSet Applied(OptionSet options, DotSettingsConvention convention)
    {
        var applied = convention.UseTabs is { } tabs
            ? options.WithChangedOption(FormattingOptions.UseTabs, LanguageNames.CSharp, tabs)
            : options;

        var sized = convention.IndentSize is { } size
            ? applied
                .WithChangedOption(FormattingOptions.IndentationSize, LanguageNames.CSharp, size)
                .WithChangedOption(FormattingOptions.TabSize, LanguageNames.CSharp, size)
            : applied;

        return convention.SpaceAfterCast is { } spaced
            ? sized.WithChangedOption(CSharpFormattingOptions.SpaceAfterCast, spaced)
            : sized;
    }

    private static string Followed(DotSettingsConvention convention) => string.Create(
            CultureInfo.InvariantCulture,
            $"NOTE no .editorconfig at or above these files sets indent_style, so whitespace followed the indentation and cast spacing the ReSharper {Path.GetFileName(convention.Path.AsSpan())} beside them sets, and Roslyn's own defaults for the rest");

    private static bool Holds(TextSpan touched, TextSpan change) =>
            touched.Contains(change) && (change.Length > 0 || change.Start < touched.End);

    private static TextChange Minimal(TextChange change, SourceText text)
    {
        var before = text.ToString(change.Span);
        var after = InEndingsOf(change.NewText ?? string.Empty, before);
        var prefix = before.AsSpan().CommonPrefixLength(after);
        var suffix = CommonSuffixLength(before.AsSpan(prefix), after.AsSpan(prefix));

        return new TextChange(new TextSpan(change.Span.Start + prefix, before.Length - prefix - suffix), after[prefix..^suffix]);
    }

    internal static int CommonSuffixLength(ReadOnlySpan<char> before, ReadOnlySpan<char> after)
    {
        var length = 0;

        while (length < before.Length && length < after.Length && before[^(length + 1)] == after[^(length + 1)])
            length++;

        return length;
    }

    private static string InEndingsOf(string after, string before) =>
            after.Contains('\r', StringComparison.Ordinal) && !before.Contains('\r', StringComparison.Ordinal)
                ? after.Replace("\r\n", "\n", StringComparison.Ordinal)
                : after;

    private static SyntaxNode HeaderKept(SyntaxNode original, SyntaxNode trimmed, UsingDirectiveSyntax[] removed)
    {
        var first = original.GetFirstToken(includeZeroWidth: true);

        if (!Array.Exists(removed, directive => directive.GetFirstToken() == first))
            return trimmed;

        var next = trimmed.GetFirstToken(includeZeroWidth: true);
        var leading = first.LeadingTrivia.AddRange(next.LeadingTrivia.SkipWhile(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia) || trivia.IsKind(SyntaxKind.WhitespaceTrivia)));

        return trimmed.ReplaceToken(next, next.WithLeadingTrivia(leading));
    }
}
