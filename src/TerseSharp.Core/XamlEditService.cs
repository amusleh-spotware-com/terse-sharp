using System.Text.RegularExpressions;

namespace TerseSharp.Core;

public static class XamlEditService
{
    public static Task<Result<string>> SetProperty(
        LoadedWorkspace workspace,
        string path,
        string target,
        string property,
        string value,
        bool dryRun,
        bool verbose) =>
        Apply(workspace, path, "xaml_set_property", target, (text, span) => Rewrite(text, span, property, value), dryRun, verbose);

    public static Task<Result<string>> RemoveElement(LoadedWorkspace workspace, string path, string target, bool dryRun, bool verbose) =>
        Apply(workspace, path, "xaml_remove_element", target, Cut, dryRun, verbose);

    public static Task<Result<string>> AddElement(
        LoadedWorkspace workspace,
        string path,
        string target,
        string markup,
        string position,
        bool dryRun,
        bool verbose) =>
        RejectPosition(position) is { } refusal
            ? Task.FromResult(refusal)
            : Apply(workspace, path, "xaml_add_element", target, (text, span) => Nest(text, span, markup, position), dryRun, verbose);

    private static Result<string> Cut(string text, TagSpan span)
    {
        var full = Whole(text, span);

        return full is null
            ? Result.Fail<string>(Errors.Invalid(
                "the element's closing tag could not be located",
                "remove it with edit_text, or target a self-closing element"))
            : Result.Ok(MarkupLayout.Removed(text, full.Value.Start, full.Value.End));
    }

    private static Result<string> Nest(string text, TagSpan span, string markup, string position)
    {
        if (position is "before")
            return Result.Ok(MarkupLayout.Before(text, span.Start, markup));

        if (Whole(text, span) is not { } whole)
            return Unclosed(position);

        if (position is "after")
            return Result.Ok(MarkupLayout.After(text, whole.Start, whole.End, markup));

        if (whole.End == span.End)
        {
            return Result.Fail<string>(Errors.Invalid(
                "the target element is self-closing and has no content to add to",
                "give it a child by editing the markup, target its parent, or pass position=before or position=after to land beside it"));
        }

        var parent = new MarkupLayout.ParentElement(text, span.Start, span.End, whole.End - (Name(text, span).Length + 3)).Trimmed();

        return Result.Ok(position is "first" ? MarkupLayout.First(parent, markup) : MarkupLayout.Last(parent, markup));
    }

    private static Result<string> Unclosed(string position) => Result.Fail<string>(Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"the target element has no matching closing tag, so position={position} cannot be resolved"),
            "pass position=before, or repair the markup"));

    public static Result<string>? RejectPosition(string position) => position is "first" or "last" or "before" or "after"
        ? null
        : Result.Fail<string>(Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"position='{position}' is not known"),
            "pass position=first or last to nest inside the target, or before or after to land beside it"));

    private static TagSpan? Whole(string text, TagSpan opening)
    {
        if (text[(opening.End - 2)..opening.End] is "/>")
            return opening;

        var name = Name(text, opening);
        var closing = MatchingClose(text, opening.End, name);

        return closing < 0 ? null : new TagSpan(opening.Start, closing + name.Length + 3 - opening.Start);
    }

    private static int MatchingClose(string text, int from, string name)
    {
        var open = string.Create(CultureInfo.InvariantCulture, $"<{name}");
        var close = string.Create(CultureInfo.InvariantCulture, $"</{name}>");
        var depth = 0;
        var index = from;

        while (index < text.Length)
        {
            var nextOpen = NextTag(text, index, open);
            var nextClose = text.IndexOf(close, index, StringComparison.Ordinal);

            if (nextClose < 0)
                return -1;

            if (nextOpen >= 0 && nextOpen < nextClose)
            {
                index = MarkupLayout.TagEnd(text, nextOpen);
                depth += text[index - 2] is '/' ? 0 : 1;
                continue;
            }

            if (depth is 0)
                return nextClose;

            depth--;
            index = nextClose + close.Length;
        }

        return -1;
    }

    private static int NextTag(string text, int from, string open)
    {
        for (var index = text.IndexOf(open, from, StringComparison.Ordinal); index >= 0;)
        {
            var after = index + open.Length;

            if (after >= text.Length || Boundary(text[after]))
                return index;

            index = text.IndexOf(open, after, StringComparison.Ordinal);
        }

        return -1;
    }

    private static bool Boundary(char character) => char.IsWhiteSpace(character) || character is '>' or '/';

    private static string Name(string text, TagSpan opening) => text[(opening.Start + 1)..opening.End]
        .TrimEnd('>', '/')
        .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
        .FirstOrDefault() ?? string.Empty;

    private static async Task<Result<string>> Apply(
        LoadedWorkspace workspace,
        string path,
        string tool,
        string target,
        Func<string, TagSpan, Result<string>> change,
        bool dryRun,
        bool verbose)
    {
        var resolved = PathGuard.Resolve(workspace, path);

        if (!resolved.IsOk)
            return Result.Fail<string>(resolved.Error!);

        var full = resolved.Value!;
        var loaded = XamlDocument.Load(full);

        if (!loaded.IsOk)
            return Result.Fail<string>(loaded.Error!);

        var located = Locate(loaded.Value!, target);

        if (!located.IsOk)
            return Result.Fail<string>(located.Error!);

        var written = await Write(workspace, tool, full, located.Value, change, dryRun, verbose).ConfigureAwait(false);

        if (written.IsOk && !dryRun)
        {
            workspace.Sync.Notice(full);
            workspace.Sync.Bumped(ChangeKind.Xaml);
        }

        return written;
    }

    private static TerseError Refusal(PolicyVerdict verdict) => Errors.PolicyViolation(verdict) with
    {
        Remedy = verdict.AllowOverride
            ? "fix the markup above, or make this edit with edit_text allowPolicy=true"
            : "fix the markup above - this project's .terse.json sets policy.allowOverride=false",
    };

    private static async Task<Result<string>> Write(
        LoadedWorkspace workspace,
        string tool,
        string full,
        int line,
        Func<string, TagSpan, Result<string>> change,
        bool dryRun,
        bool verbose)
    {
        var before = await EncodedFile.TextAsync(full, CancellationToken.None).ConfigureAwait(false);
        var span = TagSpan.At(before, line);

        if (span is null)
            return Result.Fail<string>(Errors.Invalid($"line {line} does not start an element", "call xaml_outline for the element paths"));

        var changed = change(before, span.Value);

        if (!changed.IsOk)
            return Result.Fail<string>(changed.Error!);

        var after = changed.Value!;

        if (WellFormed(after) is { } malformed)
            return Result.Fail<string>(malformed);

        var policy = await TextPolicyGate.EvaluateAsync(workspace, [new PolicySource(full, before, after)], overridden: false, CancellationToken.None).ConfigureAwait(false);

        if (!dryRun && policy.Blocks)
            return Result.Fail<string>(Refusal(policy));

        if (!dryRun)
            await AtomicWrite.TextAsync(full, after).ConfigureAwait(false);

        return Result.Ok(policy.Prefixed(dryRun, Describe(tool, PositionFormat.Relative(workspace.Root, full), before, after, dryRun, verbose)));
    }

    private static TerseError? WellFormed(string text)
    {
        try
        {
            System.Xml.Linq.XDocument.Parse(text);

            return null;
        }
        catch (System.Xml.XmlException exception)
        {
            return Errors.Invalid($"the edit would produce malformed XAML: {exception.Message}", "check the value you passed");
        }
    }

    private static Result<int> Locate(XamlDocument document, string target)
    {
        var elements = document.Elements().ToArray();
        var exact = Array.FindAll(elements, element => Matches(element, target));
        var matches = exact.Length > 0 ? exact : Array.FindAll(elements, element => EndsWith(element.Path, target));

        return matches switch
        {
            [var only] => Result.Ok(only.Line),
            [] => Result.Fail<int>(Errors.Invalid(
                $"'{target}' matched no element",
                "pass an element path, a trailing part of one, @<line> from xaml_outline, #Name or key=Key - this file's elements: " + Addresses(elements))),
            _ => Result.Fail<int>(Errors.Invalid(
                $"'{target}' matched {matches.Length} elements",
                "pass one of these, or its @<line>: " + Addresses(matches))),
        };
    }

    private static bool Matches(XamlElementInfo element, string target) => target switch
    {
        ['#', .. var name] => string.Equals(element.Name, name, StringComparison.Ordinal),
        ['k', 'e', 'y', '=', .. var key] => string.Equals(element.Key, key, StringComparison.Ordinal),
        ['@', ..] => int.TryParse(target.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var line) && element.Line == line,
        _ => string.Equals(element.Path, target, StringComparison.Ordinal),
    };

    private static Result<string> Rewrite(string text, TagSpan span, string property, string value)
    {
        var tag = text[span.Start..span.End];
        var written = string.Create(CultureInfo.InvariantCulture, $"{property}=\"{value}\"");
        var existing = Attribute(property).Match(tag);
        var replaced = existing.Success
            ? tag.Remove(existing.Index + 1, existing.Length - 1).Insert(existing.Index + 1, written)
            : MarkupLayout.WithAttribute(tag, AttributesEnd(tag), written);

        return Result.Ok(text.Remove(span.Start, span.Length).Insert(span.Start, replaced));
    }

    private static int AttributesEnd(string tag)
    {
        var close = tag.EndsWith("/>", StringComparison.Ordinal) ? tag.Length - 2 : tag.Length - 1;

        return tag.AsSpan(0, close).TrimEnd().Length;
    }

    private static Regex Attribute(string property) =>
        new(@"\s" + Regex.Escape(property) + @"\s*=\s*""[^""]*""", RegexOptions.None, TimeSpan.FromSeconds(2));

    private static string Describe(string tool, string relative, string before, string after, bool dryRun, bool verbose)
    {
        var response = new ResponseBuilder(tool, dryRun ? "dryRun" : "applied").Verbose(verbose);

        if (!dryRun && !verbose && UnifiedDiff.ChangedLines(before, after) is var quick && quick > 0)
            return response.Line(string.Create(CultureInfo.InvariantCulture, $"{relative}  changedLines={quick}")).ToString();

        var report = UnifiedDiff.Report(relative, before, after);

        response.Summary(1, 1, "files changed");

        if (dryRun && !verbose)
            response.Note("dryRun");

        response.Line(report.Text);
        response.Line(string.Create(CultureInfo.InvariantCulture, $"changedLines={report.ChangedLines}"));

        return response.ToString();
    }
    private readonly record struct TagSpan(int Start, int Length)
    {
        public int End => Start + Length;

        public static TagSpan? At(string text, int line)
        {
            var offset = Offset(text, line);
            var open = offset < 0 ? -1 : text.IndexOf('<', offset);

            return open < 0 ? null : new TagSpan(open, MarkupLayout.TagEnd(text, open) - open);
        }

        private static int Offset(string text, int line)
        {
            var offset = 0;

            for (var current = 1; current < line; current++)
            {
                offset = text.IndexOf('\n', offset);

                if (offset < 0)
                    return -1;

                offset++;
            }

            return offset;
        }
    }

    private static bool EndsWith(string path, string target)
    {
        var tail = target.AsSpan().Trim('/');

        return tail.Length > 0 && tail[0] is not ('#' or '@') && SegmentsEnd(path.AsSpan(), tail);
    }

    private static string Addresses(XamlElementInfo[] elements) =>
            string.Join(", ", elements.Take(MaxAddresses).Select(element => string.Create(CultureInfo.InvariantCulture, $"{element.Path} @{element.Line}")))
            + (elements.Length > MaxAddresses ? string.Create(CultureInfo.InvariantCulture, $" and {elements.Length - MaxAddresses} more") : string.Empty);

    private const int MaxAddresses = 8;

    private static bool SegmentsEnd(ReadOnlySpan<char> path, ReadOnlySpan<char> tail)
    {
        while (tail.Length > 0)
        {
            var pathCut = path.LastIndexOf('/');
            var tailCut = tail.LastIndexOf('/');

            if (path.IsEmpty || !SameSegment(path[(pathCut + 1)..], tail[(tailCut + 1)..]))
                return false;

            path = pathCut < 0 ? [] : path[..pathCut];
            tail = tailCut < 0 ? [] : tail[..tailCut];
        }

        return true;
    }

    private static bool SameSegment(ReadOnlySpan<char> segment, ReadOnlySpan<char> wanted) =>
            segment.SequenceEqual(wanted) || (!wanted.Contains('[') && Unindexed(segment).SequenceEqual(wanted));

    private static ReadOnlySpan<char> Unindexed(ReadOnlySpan<char> segment) =>
            segment.IndexOf('[') is > 0 and var open ? segment[..open] : segment;
}
