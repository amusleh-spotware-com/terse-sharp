using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.Server;

public sealed record GuardVerdict(bool Denied, string Reason, string? Routing = null, string? Replaces = null, string? Rewrite = null, string? Allowance = null);

public static partial class ToolGuard
{
    private static readonly string[] Extensions =
        [".cs", ".razor", ".cshtml", ".csproj", ".props", ".targets", ".sln", ".slnx", ".slnf", ".xaml", ".axaml", ".paml", ".resx", ".resw"];

    private static readonly string[] RazorSuffixes = [".razor", ".cshtml", ".razor.css", ".razor.js"];

    private static readonly string[] TextCommands =
    [
        "grep", "rg", "cat", "head", "tail", "sed", "awk", "findstr", "type",
        "find", "fd", "ls", "dir", "tree", "wc", "nl",
        "get-childitem", "gci", "get-content", "gc", "select-string", "sls",
    ];

    public static GuardVerdict Inspect(string tool, JsonObject input, string? cwd = null, ToolOverrides? overrides = null) =>
            Respected(Routed(tool, input, cwd), overrides);

    private static GuardVerdict Routed(string tool, JsonObject input, string? cwd) => tool switch
    {
        "Read" or "Write" or "Edit" or "MultiEdit" or "NotebookEdit" => OnPath(tool, Text(input, "file_path")),
        "Glob" => OnPath(tool, Text(input, "pattern")),
        "Grep" => OnGrep(input),
        "Bash" => OnBash(Text(input, "command"), cwd),
        "PowerShell" => OnPowerShell(Text(input, "command"), cwd),
        "TaskOutput" or "TaskList" => Polling(),
        _ => Allowed,
    };

    private static GuardVerdict Respected(GuardVerdict verdict, ToolOverrides? overrides) =>
            verdict.Denied && overrides is { Configured: true } configured && !Replaceable(verdict, configured)
                ? verdict with { Denied = false }
                : verdict;

    private static bool Replaceable(GuardVerdict verdict, ToolOverrides overrides)
    {
        var named = 0;

        foreach (var tool in ToolGroups.Tools)
        {
            if (!Names(verdict, tool))
                continue;

            named++;

            if (overrides.Decision(tool) is not false)
                return true;
        }

        return named is 0;
    }

    private static bool Names(GuardVerdict verdict, string tool) =>
            verdict.Replaces is { Length: > 0 } clause && Mentions(clause.AsSpan(), tool.AsSpan());

    private static bool Mentions(ReadOnlySpan<char> clause, ReadOnlySpan<char> tool)
    {
        var offset = 0;

        while (clause[offset..].IndexOf(tool, StringComparison.Ordinal) is var found and >= 0)
        {
            if (Bounded(clause, offset + found, tool.Length))
                return true;

            offset += found + tool.Length;
        }

        return false;
    }

    private static bool Bounded(ReadOnlySpan<char> clause, int start, int length) =>
        (start is 0 || !IsWord(clause[start - 1]))
            && (start + length == clause.Length || !IsWord(clause[start + length]));

    private static bool IsWord(char character) => char.IsLetterOrDigit(character) || character is '_';

    public static string Render(GuardVerdict verdict)
    {
        if (!verdict.Denied)
        {
            return verdict.Reason is { Length: > 0 }
                ? new JsonObject { ["hookSpecificOutput"] = StandingDown(verdict) }.ToJsonString()
                : "{}";
        }

        var hook = verdict.Rewrite is { Length: > 0 } rewrite ? Rewriting(verdict, rewrite) : Denying(verdict);

        return new JsonObject { ["hookSpecificOutput"] = hook }.ToJsonString();
    }

    public static async Task<int> RunAsync(TextReader input, TextWriter output, CancellationToken cancellationToken)
    {
        var payload = await input.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        var verdict = await DecideAsync(payload, cancellationToken).ConfigureAwait(false);

        await output.WriteLineAsync(Render(verdict), cancellationToken).ConfigureAwait(false);
        await LogAsync(payload, verdict, cancellationToken).ConfigureAwait(false);

        return 0;
    }

    private static async Task<GuardVerdict> DecideAsync(string payload, CancellationToken cancellationToken)
    {
        try
        {
            if (JsonNode.Parse(payload) is not JsonObject root || Text(root, "tool_name") is not { } tool)
                return Allowed;

            var cwd = Text(root, "cwd");
            var overrides = await ToolSettings.LoadAsync(cwd ?? Environment.CurrentDirectory, cancellationToken).ConfigureAwait(false);

            return Inspect(tool, root["tool_input"] as JsonObject ?? [], cwd, overrides);
        }
        catch (JsonException)
        {
            return Allowed;
        }
    }

    private static readonly GuardVerdict Allowed = new(false, string.Empty);

    private static GuardVerdict OnPath(string tool, string? path) => path is not null && Served(tool, path)
        ? new GuardVerdict(true, Reason(tool, path), PathRouting(tool, path), Replacement(tool, path))
        : Allowed;

    private static bool Served(string tool, string path) => Covered(path) && (tool is "Glob" or "Read" || !Untreed(path));

    private static GuardVerdict OnGrep(JsonObject input)
    {
        var scope = string.Join(' ', new[] { Text(input, "glob"), Text(input, "path"), Text(input, "type") }.OfType<string>());

        return Covered(scope) || DotNetType(Text(input, "type"))
            ? new GuardVerdict(true, Reason("Grep", scope.Trim()), GrepRouting(scope.Trim(), Text(input, "pattern")), Replacement("Grep", scope.Trim()))
            : Allowed;
    }

    private static bool DotNetType(string? type) =>
        type is "cs" or "csharp" or "xaml" or "razor" or "cshtml";

    private static GuardVerdict OnBash(string? command, string? cwd)
    {
        if (command is null)
            return Allowed;

        var verdict = Ruled(command, cwd);

        return verdict.Denied && Unwritten(command) is { } unwritten && Ruled(unwritten, cwd) is { Denied: false } allowed ? allowed : verdict;
    }

    private static string? Replaced(string segment, string? cwd)
    {
        var tokens = Command(segment);
        var driver = Path.GetFileNameWithoutExtension(tokens.FirstOrDefault() ?? string.Empty);

        if (driver.Equals("msbuild", StringComparison.OrdinalIgnoreCase))
            return "build";

        if (driver.Equals("git", StringComparison.OrdinalIgnoreCase))
            return (StdoutFile(segment) ?? OutputFile(tokens)) is { } target && !WritesSource(target, cwd) ? null : Git(tokens, cwd);

        if (!driver.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            return null;

        return DotNetSubcommand(tokens) switch
        {
            "build" or "msbuild" => "build",
            "test" or "vstest" => Testing(tokens),
            "format" => Formatting(tokens),
            "clean" => "clean",
            "list" => Listing(tokens),
            _ => null,
        };
    }

    private static string Formatting(string[] tokens) => Scan(tokens, Array.IndexOf(tokens, "format") + 1, []) switch
    {
        "analyzers" => "format-analyzers",
        "style" => "format-style",
        _ => "format",
    };

    private static string BuildReason(string segment, string subcommand)
    {
        var effective = Diffing(subcommand, segment);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"TerseSharp guard: '{Trim(segment.Trim())}' is replaced by the terse-sharp MCP - {BuildReplacement(effective)}. {Rationale(effective)}{Remember}");
    }

    private static string BuildReplacement(string subcommand) => subcommand switch
    {
        "build" => "use build",
        "format" => "use format for whitespace and cleanup fix=all for the analyzer code fixes; format verify=true and cleanup verify=true replace --verify-no-changes",
        "format-analyzers" => "use cleanup fix=analyzers, or cleanup verify=true fix=analyzers for --verify-no-changes - that verifies exactly what this command checks",
        "format-style" => "use cleanup fix=style, or cleanup verify=true fix=style for --verify-no-changes - that verifies exactly what this command checks",
        "clean" => "use clean",
        "list-package" => "use package_list, with vulnerable=true or outdated=true for the resolved-graph answers",
        "test-list" => "use list_tests, with contains= for the substring filter - it lists the names without running anything",
        "status" => "use changed_files, with untracked=false for --untracked-files=no, or changed_files root=<that directory> when it is not the loaded workspace",
        "diff" => "use diff_symbols, then diff_text only for the hunk text it cannot show; for a directory that is not loaded, diff_text root=<that directory>",
        "diff-cached" => "use diff_symbols staged=true, then diff_text staged=true for the hunk text it cannot show - or changed_files staged=true for the --name-only and --stat answer, one line per file",
        "diff-counts" => "use changed_files, with path= for the pathspec this command names - one line per file with the added and deleted counts and the status letter, which is exactly what --stat, --numstat, --name-only and --name-status ask for",
        "diff-cached-counts" => "use changed_files staged=true, with path= for the pathspec this command names - one line per staged file with the added and deleted counts and the status letter",
        "diff-text" => "use diff_text for that path - it returns the hunk text itself, which is the whole answer for a file that declares no C# symbols, and takes ignoreWhitespace=true for -w and unified=<n> for -U<n>",
        "diff-cached-text" => "use diff_text staged=true for that path - it returns the hunk text itself, which is the whole answer for a file that declares no C# symbols",
        "ls-files" => "use find_files tracked=true",
        "ls-remote-tags" => "use history tags=true remote=true, which merges origin's tag list into the local one and tags every row local=yes|no remote=yes|no",
        "log" => "use history, which takes path=, baseRef=, contains= for the pickaxe and message= for the subject grep",
        "show" => "use history commit=<sha>, which answers the subject and one line per file with added and deleted counts",
        "log-stat" => "use history commit=<that revision>, which answers its subject and one line per file with added and deleted counts - the whole of a one-commit --stat",
        "show-file" => "use read_text ref=<ref> path=<path>, or get_file_outline ref=<ref> path=<path> for a .cs file",
        "tag" => "use history tags=true, which lists every tag newest-first with the commit it names",
        "describe" => "use history describe=true, which answers the nearest tag, the commits since it, the short sha and whether the tree is dirty, as one line",
        _ => "use run_tests, rerun_failed or list_tests",
    };

    private static string Rationale(string subcommand) => subcommand switch
    {
        "format" or "format-analyzers" or "format-style" or "clean" => "Shelling out rewrites or deletes files outside the compile gate and returns raw CLI output; the tool returns a diff or freed-byte counters, rolls back an edit that breaks the build, names every diagnostic no fixer covers, and answers a verify in one line instead of a per-file listing.",
        "test-list" => "list_tests answers the test names a project or solution declares without running one of them, bounded and with the raw VSTest framing removed, and it takes contains=, project=, configuration= and targetFramework= exactly as run_tests does.",
        "list-package" => "package_list answers the declared references from the project file with no restore at all, and vulnerable=true or outdated=true runs the same resolved-graph audit through the shared child-process runner, workspace-relative and without the CLI's table framing.",
        "status" => "changed_files answers the whole working tree as one line per file - path, added and deleted counts, status letter - and takes baseRef=, staged= and untracked=, so the end-of-task review costs a listing instead of a diff.",
        "diff" => "A raw diff is the most expensive answer in a session; diff_symbols maps every hunk onto the declaration containing it and answers with symbol ids, and both take baseRef= and return workspace-relative paths.",
        "diff-cached" => "diff_symbols, diff_text and changed_files all take staged=true and read the index rather than the working tree, which is the question a pre-commit check asks - the first two answer the declarations and the hunk text, the third one bounded line per file.",
        "diff-counts" or "diff-cached-counts" => "changed_files is the tool that advertises this command - it answers one bounded line per file with the added and deleted counts and the status letter, which is the whole of what a --stat family diff asks for, and it takes baseRef=, path=, exclude= and staged=. diff_symbols would map hunks onto declarations, which is a different and far more expensive question.",
        "diff-text" or "diff-cached-text" => "diff_symbols answers a hunk as the C# declaration containing it, and the path this command names declares none, so it would be a dead end; diff_text returns that path's unified diff directly, bounded, workspace-relative, and it takes baseRef= and staged= as well.",
        "ls-files" => "find_files tracked=true lists the tracked files a glob selects, workspace-relative and with the build output already excluded, so telling a checked-in fixture from a scratch file needs no pipe through grep. Only the bare listing is replaced: git ls-files with any option is left alone.",
        "ls-remote-tags" => "history tags=true remote=true reads both tag lists through the same runner and answers one bounded line per tag saying which side has it, so 'was this version ever pushed?' needs no shell and no diffing two listings by eye. Only origin's tag listing is replaced: --heads, another remote and a bare ls-remote are left alone.",
        "log" or "log-stat" or "show" => "history answers the same commits workspace-relative and bounded, with the pickaxe and the subject grep as parameters instead of flags. Only git blame and index or history mutation stay on the shell.",
        "show-file" => "read_text ref= gives a revision's text the same numbering gutter, line ranges, tail=, section= and maxChars budget as the working tree, and a whole .cs file answers its outline instead of about three times the tokens.",
        "describe" => "history describe=true answers HEAD's position - nearest tag, commits since it, short sha, dirty flag - as one line through the same runner as every other git answer, so the release-state question needs no shell. Creating, deleting or verifying a tag stays on the shell.",
        "tag" => "history tags=true answers the tag list newest-first with the commit each names, bounded by maxResults and through the same runner as every other git answer. Only the listing is replaced: creating, deleting, signing or verifying a tag stays on the shell.",
        _ => "Shelling out returns raw MSBuild or VSTest output; the tool returns deduplicated diagnostics, or per-failure messages with expected/actual and one source frame.",
    };

    private static string[] Segments(string command) => Array.ConvertAll(Stages(command), stage => stage.Text);

    private static bool IsTextRead(string segment)
    {
        var first = Command(segment).FirstOrDefault() ?? string.Empty;

        return TextCommands.Contains(Path.GetFileNameWithoutExtension(first), StringComparer.OrdinalIgnoreCase);
    }

    private static bool Covered(string text) => Tokens(text).Any(IsDotNet) || Braced(text);

    private static readonly char[] Separators = [' ', '\t', '"', '\'', '=', ',', '(', ')', '\n', '\r'];

    private static readonly char[] Wrappers = ['"', '\'', '`', '(', ')', '{', '}'];

    private static string[] Tokens(string text) =>
        text.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

    private static bool IsDotNet(string token)
    {
        var trimmed = token.TrimEnd('.', ':', ';');
        var extension = Path.GetExtension(trimmed);

        return Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase) || IsRazorFile(trimmed);
    }

    private static bool IsResource(string text) => Tokens(text)
        .Select(token => Path.GetExtension(token.TrimEnd('.', ':', ';')))
        .Any(extension => extension is ".resx" or ".resw");

    private static string Reason(string tool, string target) => string.Create(
        CultureInfo.InvariantCulture,
        $"TerseSharp guard: {tool} on '{Trim(target)}' is C#/.NET source. Use the terse-sharp MCP instead - {Replacement(tool, target)}. Read the tool's remedy: line rather than falling back to a built-in.{Freshness(tool, target)}");

    private static bool IsRazorFile(string token) =>
        RazorSuffixes.Any(suffix => token.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));

    private static bool IsRazor(string text) => Tokens(text)
        .Select(token => token.TrimEnd('.', ':', ';'))
        .Any(IsRazorFile);

    private static string Razor(string tool) => tool switch
    {
        "Read" => "razor_outline, razor_component or razor_codebehind",
        "Grep" => "razor_find, find_usages or search_symbols",
        "Glob" => "find_files",
        "Write" or "Edit" or "MultiEdit" or "NotebookEdit" =>
            "razor_set_attribute, razor_add_element, razor_remove_element, razor_set_directive or replace_symbol_body",
        _ => "the matching razor_ tool",
    };

    private static string Replacement(string tool, string target) => target switch
    {
        var razor when IsRazor(razor) => Razor(tool),
        var resource when IsResource(resource) => Resource(tool),
        var markup when IsMarkup(markup) => Markup(tool),
        _ => Code(tool, target),
    };

    private static string Resource(string tool) => tool switch
    {
        "Read" => "resx_get, resx_find or resx_validate",
        "Grep" => "resx_find, resx_usages or resx_validate",
        "Glob" or "Bash" => "resx_files, resx_find or resx_validate before find_files - the resx tools answer from one index and keep the family grouping",
        "Write" or "Edit" or "MultiEdit" or "NotebookEdit" => "resx_set, resx_remove or resx_rename",
        _ => "the matching resx_ tool",
    };

    private static string Code(string tool, string target) => tool switch
    {
        "Read" => "get_file_outline, get_symbol_source, xaml_outline or read_text",
        "Grep" => "search_symbols, find_usages, find_implementations, search_text or xaml_find",
        "Glob" => "find_files",
        "Size" => "find_files stamps=true",
        "Write" or "Edit" or "MultiEdit" or "NotebookEdit" => Writer(target),
        _ => "the matching terse-sharp tool",
    };

    private static string Trim(string target) => target.Length <= 120 ? target : target[..120] + "...";

    private static string? Text(JsonObject input, string name) =>
        input[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string Writer(string target)
    {
        if (!IsCSharp(target) || File.Exists(target))
            return Editors;

        return Path.IsPathRooted(target)
            ? Creator
            : Editors + ", or " + Creator + " when the file does not exist yet";
    }

    private const string Editors =
        "replace_symbol_body, replace_symbol, add_member, rename_symbol, xaml_set_property or edit_text";

    private static bool IsCSharp(string text) => Tokens(text)
        .Select(token => Path.GetExtension(token.TrimEnd('.', ':', ';')))
        .Any(extension => extension.Equals(".cs", StringComparison.OrdinalIgnoreCase));

    private static string Freshness(string tool, string target) => IsWrite(tool) && IsCSharp(target)
        ? " A file you create or edit through write_text is picked up automatically - every semantic tool sees it on the next call, with no reload."
        : string.Empty;
    private const string Creator =
        "write_text(path, content, force=true) to create it, then add_member or replace_symbol";

    private static bool IsWrite(string tool) => tool is "Write" or "Edit" or "MultiEdit" or "NotebookEdit";
    private static bool IsMarkup(string text) => Tokens(text)
        .Select(token => token.TrimEnd('.', ':', ';'))
        .Any(token => MarkupExtensions.Contains(Path.GetExtension(token), StringComparer.OrdinalIgnoreCase)
            || MarkupTypes.Contains(token, StringComparer.OrdinalIgnoreCase));

    private static string Markup(string tool) => tool switch
    {
        "Read" => "xaml_outline, xaml_names, xaml_resources, xaml_codebehind or read_text",
        "Grep" => "xaml_find, xaml_resolve, xaml_styles, find_usages or search_text",
        "Glob" or "Bash" => "xaml_find, xaml_resolve or xaml_styles before find_files - globbing XAML is nearly always a search for a key, a name or a style",
        "Write" or "Edit" or "MultiEdit" or "NotebookEdit" =>
            "xaml_set_property, xaml_add_element, xaml_remove_element or edit_text",
        _ => "the matching xaml_ tool",
    };

    private static readonly string[] MarkupExtensions = [".xaml", ".axaml", ".paml"];

    private static readonly string[] MarkupTypes = ["xaml", "axaml", "paml"];

    private static readonly string[] GitGlobals = ["-C", "-c", "--git-dir", "--work-tree", "--namespace"];

    private const string Remember = " Remember it: do not run this in Bash again - the tool answers it.";

    private static string? Subcommand(string[] tokens, int start) =>
        tokens.Skip(start).FirstOrDefault(token => !token.StartsWith('-'));

    private static string? DotNetSubcommand(string[] tokens)
    {
        var subcommand = Subcommand(tokens, 1);

        return subcommand is "watch" ? Scan(tokens, Array.IndexOf(tokens, "watch") + 1, WatchGlobals) : subcommand;
    }

    private static string? Git(string[] tokens, string? cwd)
    {
        var subcommand = Scan(tokens, 1, GitGlobals);
        var directed = Directed(tokens, cwd, subcommand);

        return subcommand switch
        {
            "status" when IsDotNetTree(directed) => "status",
            "diff" when IsDotNetTree(directed) && !Unserved(tokens) => Cached(tokens),
            "ls-files" when IsDotNetTree(directed) && Unflagged(tokens, "ls-files") => "ls-files",
            "ls-remote" when IsDotNetTree(directed) && RemoteTagListing(tokens) => "ls-remote-tags",
            "log" when IsDotNetTree(directed) && LoggedRevision(tokens) is not null => "log-stat",
            "log" when IsDotNetTree(directed) && !Shaped(tokens) => "log",
            "show" when IsDotNetTree(directed) && !Scripted(tokens) => Showing(tokens),
            "tag" when IsDotNetTree(directed) && TagListing(tokens) => "tag",
            "describe" when IsDotNetTree(directed) && Described(tokens) => "describe",
            _ => null,
        };
    }

    private static bool Scripted(string[] tokens) => Array.Exists(
        tokens,
        token => token.StartsWith("--format", StringComparison.Ordinal)
            || token.StartsWith("--pretty", StringComparison.Ordinal)
            || token is "-s" or "--name-only" or "--name-status");

    private static bool Shaped(string[] tokens) => Scripted(tokens) || Array.Exists(
            tokens,
            token => token.StartsWith("--author", StringComparison.Ordinal)
                || token.StartsWith("-L", StringComparison.Ordinal)
                || token is "-p" or "--patch" or "--stat" or "--numstat" or "--shortstat"
                    or "--follow" or "--graph" or "--reverse");

    private static string Showing(string[] tokens) =>
            Array.Exists(tokens, token => token.Contains(':', StringComparison.Ordinal) && !token.StartsWith('-')) ? "show-file" : "show";

    private static string Directed(string[] tokens, string? cwd, string? subcommand)
    {
        var here = cwd is { Length: > 0 } ? cwd : Environment.CurrentDirectory;
        var root = Changed(tokens, here);
        var operands = subcommand is { Length: > 0 } ? Array.IndexOf(tokens, subcommand) + 1 : tokens.Length;

        return Operand(tokens, root, operands) ?? root;
    }

    private static string Changed(string[] tokens, string cwd)
    {
        var root = cwd;

        for (var index = 1; index < tokens.Length - 1; index++)
        {
            if (tokens[index] is "-C" && Under(root, tokens[index + 1]) is { } target && Directory.Exists(target))
                root = target;
        }

        return root;
    }

    private static string? Operand(string[] tokens, string root, int start)
    {
        for (var index = start; index < tokens.Length; index++)
        {
            if (tokens[index].StartsWith('-'))
                continue;

            var candidate = Under(root, tokens[index]);

            if (Directory.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static string Under(string root, string path) =>
        Path.IsPathRooted(path) ? path : Path.Combine(root, path);

    private static readonly string[] SolutionMarkers = ["*.sln", "*.slnx", "*.slnf", "*.csproj", "*.fsproj", "*.vbproj"];

    private static readonly string[] WatchGlobals =
        ["--project", "-p", "--launch-profile", "-lp", "--framework", "-f", "--configuration", "-c", "--property", "--verbosity", "-v"];

    private static string? Scan(string[] tokens, int start, string[] globals)
    {
        for (var index = start; index > 0 && index < tokens.Length; index++)
        {
            if (tokens[index] is "--")
                return null;

            if (globals.Contains(tokens[index], StringComparer.Ordinal))
                index++;
            else if (!tokens[index].StartsWith('-'))
                return tokens[index];
        }

        return null;
    }

    private static bool IsDotNetTree(string? cwd) => Marker(cwd) is not null;

    internal static string? Marker(string? cwd)
    {
        try
        {
            return Walk(cwd is { Length: > 0 } ? cwd : Environment.CurrentDirectory);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string? Walk(string start)
    {
        for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
        {
            if (Marked(directory) is { } marker)
                return marker;
        }

        return null;
    }

    private static string? Marked(DirectoryInfo directory)
    {
        try
        {
            return directory.Exists
                ? SolutionMarkers.SelectMany(directory.EnumerateFiles).Select(file => file.FullName).FirstOrDefault()
                : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static string Bare(string token) => token.Trim(Wrappers);

    private const int Joined = -1;
    private const int MaxUnrolledWords = 16;

    private static GuardVerdict? Iterating(string command, string? cwd, GuardVerdict allowed)
    {
        if (Pipelines(command).Count(pipeline => Tokenized(Unkeyworded(pipeline.Text)) is ["for", _, "in", ..]) > 1)
            return null;

        for (var pass = 0; pass < MaxUnrolledWords; pass++)
        {
            if (Unrolled(command, pass) is not { } unrolled)
                return allowed;

            if (Blocking(Stages(unrolled), unrolled, cwd, command) is { Denied: true } denied)
                return denied;
        }

        return null;
    }

    private static string[] Words(string text) =>
        text.AsSpan().IndexOfAny('"', '\'') >= 0 && Quoted(text) is { } words
            ? words
            : text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string[]? Quoted(string text)
    {
        var words = new List<string>();
        var quote = '\0';
        var start = -1;

        for (var index = 0; index < text.Length; index++)
        {
            quote = Quote(quote, text[index]);
            var gap = text[index] is ' ' && quote is '\0';

            if (gap && start >= 0)
                words.Add(text[start..index]);

            start = gap ? -1 : start < 0 ? index : start;
        }

        if (start >= 0 && quote is '\0')
            words.Add(text[start..]);

        return quote is '\0' ? [.. words] : null;
    }

    private static bool IsAssignment(string token) =>
        !token.StartsWith('-') && token.IndexOf('=', StringComparison.Ordinal) > 0;

    private static string[] Command(string segment)
    {
        var outer = Tokenized(Substituted(segment));

        return outer.Length > 0
            ? outer
            : Tokenized(segment.Replace("$(", " ", StringComparison.Ordinal));
    }

    private static bool Unflagged(string[] tokens, string subcommand)
    {
        var start = Array.IndexOf(tokens, subcommand);

        if (start < 0)
            return false;

        for (var index = start + 1; index < tokens.Length; index++)
        {
            if (tokens[index].StartsWith('-'))
                return false;
        }

        return true;
    }

    private static string Call(string tool, string name, string value) => string.Create(
        CultureInfo.InvariantCulture,
        $"{tool} {name}=\"{Trim(value)}\"");

    private static string OutlineTool(string target) => target switch
    {
        var razor when IsRazor(razor) => "razor_outline",
        var resource when IsResource(resource) => "resx_get",
        var markup when IsMarkup(markup) => "xaml_outline",
        var code when IsCSharp(code) => "get_file_outline",
        _ => "read_text",
    };

    private static string EditTool(string target) => target switch
    {
        var razor when IsRazor(razor) => "razor_set_attribute",
        var resource when IsResource(resource) => "resx_set",
        var markup when IsMarkup(markup) => "xaml_set_property",
        var code when IsCSharp(code) => "replace_symbol_body",
        _ => "edit_text",
    };

    private static string PathRouting(string tool, string target) => tool switch
    {
        "Read" => Call(OutlineTool(target), "path", target),
        "Glob" => Call("find_files", "glob", target),
        _ => EditRouting(target),
    };

    private static string EditRouting(string target) => IsCSharp(target) && !IsRazor(target)
        ? Call("get_file_outline", "path", target) + ", then replace_symbol_body symbolId=<a member it lists>"
        : Call(EditTool(target), "path", target);

    private static string SearchTool(string scope) => scope switch
    {
        var razor when IsRazor(razor) => "razor_find",
        var resource when IsResource(resource) => "resx_find",
        var markup when IsMarkup(markup) => "xaml_find",
        _ => "search_text",
    };

    private static string GrepRouting(string scope, string? pattern) =>
        Call(SearchTool(scope), "query", pattern is { Length: > 0 } text ? text : scope);

    private static string BashRouting(string segment)
    {
        var kind = TextKind(segment);

        if (kind is not "Size" && CoveredOperand(segment) is { } covered)
            return Call(OutlineTool(covered), "path", covered);

        var operand = PathOperands(segment) is [var first, ..] ? Bare(first) : "<path>";

        return kind switch
        {
            "Grep" when SearchesAPattern(segment) => "search_text query=\"<the literal>\" glob=\"" + operand + "\"",
            "Glob" => Call("find_files", "glob", operand),
            "Size" => Call("find_files", "glob", operand) + " stamps=true",
            "Edit" => Call("edit_text", "path", operand),
            _ => Call("read_text", "path", operand),
        };
    }

    private static bool SearchesAPattern(string segment) =>
        PatternSearchers.Contains(Path.GetFileNameWithoutExtension(Command(segment).FirstOrDefault() ?? string.Empty), StringComparer.OrdinalIgnoreCase);

    private static readonly string[] PatternSearchers = ["grep", "rg", "findstr", "select-string", "sls"];

    private static string BuildRouting(string subcommand) => subcommand switch
    {
        "build" => "build",
        "test" => "run_tests",
        "test-list" => "list_tests",
        "list-package" => "package_list",
        "clean" => "clean",
        "format" => "format, then cleanup fix=all",
        "format-analyzers" => "cleanup fix=analyzers",
        "format-style" => "cleanup fix=style",
        "status" => "changed_files",
        "diff" => "diff_symbols",
        "diff-cached" => "diff_symbols staged=true",
        "diff-counts" => "changed_files",
        "diff-cached-counts" => "changed_files staged=true",
        "diff-text" => "diff_text",
        "diff-cached-text" => "diff_text staged=true",
        "ls-files" => "find_files tracked=true",
        "ls-remote-tags" => "history tags=true remote=true",
        "log" => "history",
        "show" => "history",
        "log-stat" => "history",
        "show-file" => "read_text",
        "tag" => "history tags=true",
        "describe" => "history describe=true",
        _ => "run_tests",
    };

    internal static string Entry(string payload, GuardVerdict verdict)
    {
        var root = Parsed(payload);
        var input = root["tool_input"] as JsonObject ?? [];

        return new JsonObject
        {
            ["tool"] = Text(root, "tool_name"),
            ["denied"] = verdict.Denied && verdict.Rewrite is not { Length: > 0 },
            ["rewrite"] = verdict.Rewrite,
            ["standDown"] = !verdict.Denied && verdict.Reason.Length is not 0,
            ["routing"] = verdict.Routing,
            ["reason"] = verdict.Reason is { Length: > 0 } reason ? reason : null,
            ["allowance"] = verdict.Allowance,
            ["cwd"] = Text(root, "cwd"),
            ["session"] = Text(root, "session_id"),
            ["transcript"] = Text(root, "transcript_path"),
            ["command"] = Text(input, "command"),
            ["path"] = Text(input, "file_path") ?? Text(input, "pattern"),
        }.ToJsonString();
    }

    private static async Task LogAsync(string payload, GuardVerdict verdict, CancellationToken cancellationToken)
    {
        if (Environment.GetEnvironmentVariable("TERSE_GUARD_LOG") is not { Length: > 0 } path)
            return;

        try
        {
            var line = Encoding.UTF8.GetBytes(Entry(payload, verdict) + "\n");

            await using var stream = new FileStream(
                path,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite,
                bufferSize: 4096,
                FileOptions.Asynchronous);

            await stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static JsonObject Parsed(string payload)
    {
        try
        {
            return JsonNode.Parse(payload) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static GuardCoverage Coverage(string? cwd)
    {
        var probes = Probes(cwd);
        var detail = string.Join(' ', probes.Select(probe => probe.Name + '=' + (probe.Denied ? "denied" : "allowed")));

        return new GuardCoverage(detail, probes.All(probe => probe.Denied));
    }

    private static (string Name, bool Denied)[] Probes(string? cwd) =>
        [
            ("read-cs", Inspect("Read", Payload("file_path", Path.Combine(cwd ?? ".", "Program.cs")), cwd).Denied),
            ("bash-text", Inspect("Bash", Payload("command", "grep -rn Submit Program.cs"), cwd).Denied),
            ("dotnet-build", Inspect("Bash", Payload("command", "dotnet build"), cwd).Denied),
            ("dotnet-test", Inspect("Bash", Payload("command", "dotnet test"), cwd).Denied),
            ("git-status", Inspect("Bash", Payload("command", "git status"), cwd).Denied),
            ("git-diff", Inspect("Bash", Payload("command", "git diff"), cwd).Denied),
        ];

    private static JsonObject Payload(string name, string value) => new() { [name] = value };

    private static string? Listing(string[] tokens) =>
        Array.Exists(tokens, token => token.Equals("package", StringComparison.OrdinalIgnoreCase)) ? "list-package" : null;

    private static string Testing(string[] tokens) => Array.Exists(
        tokens,
        token => token.Equals("--list-tests", StringComparison.OrdinalIgnoreCase)
            || token.Equals("--listtests", StringComparison.OrdinalIgnoreCase)
            || token.Equals("-lt", StringComparison.OrdinalIgnoreCase))
        ? "test-list"
        : "test";

    private static bool Described(string[] tokens) =>
        !Array.Exists(tokens, token => token.StartsWith("--", StringComparison.Ordinal)
            && token is not ("--tags" or "--long" or "--dirty" or "--always"))
        && Subcommand(tokens, Array.IndexOf(tokens, "describe") + 1) is null;

    private static bool TagListing(string[] tokens) =>
        Array.Exists(tokens, token => token is "--list" or "-l") || Subcommand(tokens, Array.IndexOf(tokens, "tag") + 1) is null;

    private static string Masked(string command)
    {
        if (command.AsSpan().IndexOfAny('"', '\'') < 0)
            return Revisions(Redirections(command));

        var masked = command.ToCharArray();
        var quote = '\0';

        for (var index = 0; index < masked.Length; index++)
        {
            var current = masked[index];

            quote = Quote(quote, current);

            if (quote is not '\0' && current != quote)
                masked[index] = 'x';
        }

        MaskRedirections(masked);
        MaskRevisions(masked);

        return new string(masked);
    }

    private static char Quote(char quote, char current) => (quote, current) switch
    {
        ('\0', '"') or ('\0', '\'') => current,
        _ when quote == current => '\0',
        _ => quote,
    };

    private static int Operator(ReadOnlySpan<char> text) => text switch
    {
        ['&', '&', ..] or ['|', '|', ..] => 2,
        ['|', ..] or [';', ..] or ['\n', ..] => 1,
        _ => 0,
    };

    private static string Nothing(bool compound, string unfenceable) => compound
        ? " This is a compound command and NO part of the command ran" + Because(unfenceable) + ". 'Call this instead' names the tool call for every denied segment, and every segment nothing replaces: chained with && when re-issuing them together is sound, listed one by one when it is not."
        : string.Empty;

    private static string Cached(string[] tokens) =>
            Array.Exists(tokens, token => token is "--cached" or "--staged") ? "diff-cached" : "diff";

    private static readonly string[] SearchCommands =
            ["grep", "rg", "sed", "awk", "findstr", "wc", "select-string", "sls"];
    private static readonly string[] ListCommands =
            ["find", "fd", "ls", "dir", "tree", "get-childitem", "gci"];

    private static string TextKind(string segment)
    {
        var command = Command(segment);
        var name = Path.GetFileNameWithoutExtension(command.FirstOrDefault() ?? string.Empty);

        return name switch
        {
            _ when Rewrites(name, command) => "Edit",
            "wc" when Array.Exists(command, token => token is "-c" or "--bytes") => "Size",
            "ls" when Array.Exists(command, LongListing) => "Size",
            _ when SearchCommands.Contains(name, StringComparer.OrdinalIgnoreCase) => "Grep",
            _ when ListCommands.Contains(name, StringComparer.OrdinalIgnoreCase) => "Glob",
            _ => "Read",
        };
    }

    private static bool Rewrites(string name, string[] command) =>
        name.Equals("sed", StringComparison.OrdinalIgnoreCase)
            && Array.Exists(command, token => token.StartsWith("-i", StringComparison.Ordinal) || token.StartsWith("--in-place", StringComparison.Ordinal));

    private static GuardVerdict Denial(Stage stage, string? cwd, bool compound, string unfenceable = "")
    {
        var direct = Direct(stage, cwd, compound, unfenceable);

        return direct.Denied || !stage.Text.Contains("$(", StringComparison.Ordinal) || Unresolved(stage.Text)
            ? direct
            : Direct(stage with { Text = stage.Text.Replace("$(", " ", StringComparison.Ordinal), Fed = false }, cwd, compound, unfenceable);
    }

    private static string Reissue(List<string> calls, List<string> allowed, bool anded)
    {
        var made = string.Join("  then  ", calls);

        if (allowed.Count is 0)
            return made;

        return anded
            ? made + "  then re-issue the allowed remainder in Bash: " + string.Join(" && ", allowed)
            : made + "  |  not replaced, re-issue each in Bash as it stands: " + string.Join("  |  ", allowed);
    }

    private static readonly string[] SleepCommands = ["sleep", "start-sleep"];
    private static readonly string[] LoopKeywords = ["while", "until", "for", "foreach"];

    private static bool IsSleep(string token) =>
        SleepCommands.Contains(Path.GetFileNameWithoutExtension(Bare(token)), StringComparer.OrdinalIgnoreCase);

    private static bool Sleeping(string command)
    {
        var masked = Masked(command);
        var segments = Segments(masked);

        return Array.Exists(Tokens(masked), token => LoopKeywords.Contains(Bare(token), StringComparer.OrdinalIgnoreCase))
            ? Unlooped(segments)
            : Array.Exists(segments, IsSleepCall) || HostedSleep(command);
    }

    private static GuardVerdict Napping() => new(true, SleepReason);

    private const string SleepReason = "TerseSharp guard: a bare 'sleep' is not how you wait - across one measured week it declared 25 307 seconds and cost 7.0 h of real wall clock in 156 calls, largest single 580 s. Background work notifies you: Bash(run_in_background: true) and Agent(run_in_background: true) both re-invoke you when they finish, and TaskList/TaskGet/TaskOutput answer status in one call. If you need the result to continue and have nothing else to do, END THE TURN - stopping is free, sleeping is billed. The only sleep this guard allows is the sub-second pause inside a loop that also detects the process dying: while :; do kill -0 \"$PID\" || break; sleep 1; done";
    private const string Priced = " Measured over one week, the shell text tools cost 2 369 Bash calls and 18.1 h - 51.5% of all Bash wall time - at a 13.2% error rate; the terse-sharp answer is one call.";

    private static GuardVerdict Compound(string command, string? cwd)
    {
        var stages = Stages(command);

        if (stages.Length <= 1)
            return Blocking(stages, command, cwd);

        var stripped = Unfenceable(command) switch
        {
            { Length: 0 } => Splitting(command, cwd),
            AndChain => Trailing(command, cwd),
            _ => null,
        };

        return stripped ?? Blocking(stages, command, cwd);
    }

    private static bool IsSleepCall(string segment) =>
        IsSleep(Command(segment).FirstOrDefault() ?? string.Empty);

    private static bool OnlyAnded(string command) =>
        Masked(command).Replace("&&", "  ", StringComparison.Ordinal).AsSpan().IndexOfAny("&|;\n") < 0;

    private readonly record struct Pipeline(string Lead, string Text);

    private readonly record struct Judgement(Pipeline Pipeline, GuardVerdict Verdict);

    private static readonly SearchValues<char> Hazards = SearchValues.Create("(){}`<>$#");
    private static readonly string[] ShellKeywords =
        [
            "for", "foreach", "while", "until", "do", "done", "if", "then",
        "elif", "else", "fi", "case", "esac", "select", "function",
    ];

    private static bool Backgrounded(ReadOnlySpan<char> masked)
    {
        for (var index = masked.IndexOf('&'); index >= 0; index = Ampersand(masked, index))
        {
            if (!masked[index..].StartsWith("&&", StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static int Ampersand(ReadOnlySpan<char> masked, int index)
    {
        var next = masked[(index + 2)..].IndexOf('&');

        return next < 0 ? -1 : index + 2 + next;
    }

    private static bool Keyworded(string masked) =>
            Array.Exists(Tokens(masked), token => ShellKeywords.Contains(Bare(token), StringComparer.OrdinalIgnoreCase));

    private static int Divider(ReadOnlySpan<char> text) => text switch
    {
        ['&', '&', ..] => 2,
        [';', ..] or ['\n', ..] => 1,
        _ => 0,
    };

    private static (int Index, int Width) NextDivider(ReadOnlySpan<char> masked, int start)
    {
        for (var index = start; index < masked.Length; index++)
        {
            if (Divider(masked[index..]) is var width and > 0)
                return (index, width);
        }

        return (masked.Length, 0);
    }

    private static List<Pipeline> Pipelines(string command)
    {
        var masked = Sealed(command).AsSpan();
        var pipelines = new List<Pipeline>();
        var lead = string.Empty;
        var start = 0;

        while (NextDivider(masked, start) is var (index, width) && width > 0)
        {
            pipelines.Add(new Pipeline(lead, command[start..index]));
            lead = command.Substring(index, width);
            start = index + width;
        }

        pipelines.Add(new Pipeline(lead, command[start..]));

        return pipelines;
    }

    private static GuardVerdict Judged(string pipeline, string? cwd, bool adrift = false)
    {
        foreach (var stage in Stages(pipeline))
        {
            var verdict = Denial(stage with { Adrift = adrift }, cwd, false);

            if (verdict.Denied)
                return verdict;
        }

        return Allowed;
    }

    private static string Rejoined(List<Pipeline> kept)
    {
        var capacity = 0;

        foreach (var pipeline in kept)
            capacity += pipeline.Lead.Length + pipeline.Text.Length;

        var builder = new StringBuilder(capacity);

        foreach (var pipeline in kept)
            builder.Append(builder.Length is 0 ? string.Empty : pipeline.Lead).Append(pipeline.Text);

        return builder.ToString().Trim();
    }

    private static string Stripped(List<Judgement> dropped, int total)
    {
        var names = string.Join(" and ", dropped.ConvertAll(entry => "'" + entry.Pipeline.Text.Trim() + "'"));

        return string.Create(
            CultureInfo.InvariantCulture,
            $"TerseSharp guard: this is a batch, so the rest of it RAN - only {dropped.Count} of its {total} parts were stripped out, {names}, because the terse-sharp MCP answers them. Exactly what is quoted there produced no output, a whole pipeline at a time; everything else ran, and what followed the stripped part is no longer gated on it. Do not re-issue the quoted commands in Bash.");
    }

    private static GuardVerdict? Splitting(string command, string? cwd)
    {
        var pipelines = Pipelines(command);

        if (!Uniform(pipelines))
            return null;

        var judged = Judging(pipelines.FindAll(static pipeline => !pipeline.Text.AsSpan().IsWhiteSpace()), command, cwd);
        var kept = judged.FindAll(entry => !entry.Verdict.Denied);
        var dropped = judged.FindAll(entry => entry.Verdict.Denied);

        if (Unsplittable(kept, dropped))
            return null;

        return dropped[0].Verdict with
        {
            Reason = Stripped(dropped, judged.Count),
            Routing = Routes(dropped),
            Rewrite = Rejoined(kept.ConvertAll(entry => entry.Pipeline)),
        };
    }

    private static GuardVerdict Blocking(Stage[] stages, string command, string? cwd, string? origin = null)
    {
        var judged = Detached(stages);
        var bodies = Opaque(judged, Embodied(judged, command));
        var compound = judged.Length > 1;
        var unfenceable = compound ? Unfenceable(command) : string.Empty;
        var directories = Directories(command, cwd, judged.Length);
        var (text, placed) = Placing(judged, command, origin);
        var allowed = new List<Placement>(judged.Length);
        var calls = new List<string>();
        var attached = false;
        GuardVerdict? refused = null;
        string? allowance = null;

        for (var index = 0; index < judged.Length; index++)
        {
            var stage = judged[index];
            var directory = directories is null ? new StageDirectory(cwd, false) : directories[index];
            var verdict = bodies[index] ? Allowed : Denial(stage with { Text = Unkeyworded(stage.Text), Adrift = directory.Adrift }, directory.Here, compound, unfenceable);

            attached = Listed(allowed, placed[index], attached, verdict.Denied);

            if (!verdict.Denied)
            {
                allowance ??= verdict.Allowance;

                continue;
            }

            refused ??= verdict;

            if (verdict.Routing is { Length: > 0 } routing && !calls.Contains(routing, StringComparer.Ordinal))
                calls.Add(routing);
        }

        return refused is not null
            ? refused with { Routing = Reissue(calls, Grouped(allowed, placed, text).ConvertAll(entry => text[entry.Span].Trim()), OnlyAnded(command)) }
            : Unreplaced(allowance);
    }

    private static JsonObject Denying(GuardVerdict verdict)
    {
        var hook = new JsonObject
        {
            ["hookEventName"] = "PreToolUse",
            ["permissionDecision"] = "deny",
            ["permissionDecisionReason"] = verdict.Reason,
        };

        if (verdict.Routing is { Length: > 0 } routing)
            hook["additionalContext"] = "Call this instead: " + routing + SchemaLoad.For(routing);

        return hook;
    }

    private static JsonObject Rewriting(GuardVerdict verdict, string rewrite) => new()
    {
        ["hookEventName"] = "PreToolUse",
        ["updatedInput"] = new JsonObject { ["command"] = GuardNotice.Prefixed(rewrite, verdict.Routing) },
        ["additionalContext"] = verdict.Reason + Calling(verdict.Routing),
    };

    private static string Calling(string? routing) =>
            routing is { Length: > 0 } ? " Call this instead: " + routing + SchemaLoad.For(routing) : string.Empty;

    private static bool Escaping(ReadOnlySpan<char> command)
    {
        var quote = '\0';

        for (var index = 0; index < command.Length; index++)
        {
            if (command[index] is not '\\' || quote is '\'')
            {
                quote = Quote(quote, command[index]);

                continue;
            }

            if (index + 1 == command.Length || Escapes(quote, command[index + 1]))
                return true;

            index++;
        }

        return false;
    }

    private static readonly SearchValues<char> Escapable = SearchValues.Create("\"'`\\;&|<>$(){}# \t\r\n");

    private static bool Uniform(List<Pipeline> pipelines) =>
            pipelines.Select(pipeline => pipeline.Lead)
                .Where(lead => lead.Length is not 0)
                .Distinct(StringComparer.Ordinal)
                .Count() is <= 1;

    private static string Routes(List<Judgement> dropped) =>
            string.Join("  then  ", dropped.Select(entry => entry.Verdict.Routing).OfType<string>().Distinct(StringComparer.Ordinal));

    private static string Around(string command, int at, string what)
    {
        var start = Math.Max(0, at - 16);
        var end = Math.Min(command.Length, at + 16);

        return string.Create(CultureInfo.InvariantCulture, $"{what} at offset {at}, in \"{command.AsSpan(start, end - start)}\"");
    }

    private static string Unfenceable(string command)
    {
        var masked = Sealed(command);

        if (masked.AsSpan().IndexOfAny(Hazards) is var hazard and >= 0)
            return Around(command, hazard, "'" + masked[hazard] + "'");

        if (masked.IndexOf("||", StringComparison.Ordinal) is var either and >= 0)
            return Around(command, either, "'||'");

        if (Escaping(Bodiless(command).AsSpan()))
            return "a backslash escape";

        if (Backgrounded(masked.AsSpan()))
            return "a background '&'";

        if (Keyworded(masked))
            return "a shell keyword";

        return masked.Contains("&&", StringComparison.Ordinal) ? AndChain : string.Empty;
    }

    private static string Because(string unfenceable) => unfenceable.Length is 0
        ? string.Empty
        : ", because it carries " + unfenceable + ", which cannot be rewritten soundly - re-issue that ONE segment on its own instead of re-deriving the whole command";

    private static readonly SearchValues<char> PathMarks = SearchValues.Create("/\\");
    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdefABCDEF");

    private static string BuildRouting(string subcommand, string segment) =>
        BuildRouting(Diffing(subcommand, segment)) + GitArguments(subcommand, segment);

    private static string GitArguments(string subcommand, string segment) => subcommand switch
    {
        "log" => LogArguments(segment),
        "log-stat" => " commit=" + LoggedRevision(Tokens(segment)),
        "show" => CommitArgument(segment),
        "status" or "diff" or "diff-cached" => DiffArguments(segment),
        _ => string.Empty,
    };

    private static string LogArguments(string segment)
    {
        var count = 0;
        string? path = null;
        string? contains = null;
        string? message = null;
        var previous = string.Empty;
        var separated = false;

        foreach (var token in Tokens(segment))
        {
            count = Counted(token, previous, count);
            path ??= PathOperand(token, separated);
            contains ??= Contained(token, previous);
            message ??= Messaged(token, previous);
            separated |= token is "--";
            previous = token;
        }

        return Appended("maxResults", count > 0 ? count.ToString(CultureInfo.InvariantCulture) : null)
            + Appended("path", path)
            + Appended("contains", contains)
            + Appended("message", message);
    }

    private static string DiffArguments(string segment)
    {
        string? baseRef = null;
        var tokens = Tokens(segment);

        foreach (var token in tokens)
            baseRef ??= RefOperand(token);

        return Appended("baseRef", baseRef)
            + Appended("path", DiffPath(segment))
            + Appended("ignoreWhitespace", Array.Exists(tokens, token => token is "-w" or "--ignore-all-space") ? "true" : null)
            + Appended("unified", Unified(segment));
    }

    private static string CommitArgument(string segment)
    {
        foreach (var token in Tokens(segment))
        {
            if (IsSha(token))
                return " commit=" + token;
        }

        return string.Empty;
    }

    private static string Appended(string name, string? value) =>
        value is { Length: > 0 } ? string.Create(CultureInfo.InvariantCulture, $" {name}={value}") : string.Empty;

    private static int Counted(string token, string previous, int current)
    {
        if (current > 0)
            return current;

        if (previous is "--max-count" or "-n")
            return int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var after) ? after : current;

        var digits = token.StartsWith('-') && token.Length > 1 ? token.AsSpan(1) : default;

        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : current;
    }

    private static string? PathOperand(string token, bool separated) =>
            !token.StartsWith('-') && !token.Contains("..", StringComparison.Ordinal) && (separated || HasExtension(token.AsSpan()))
                ? token
                : null;

    private static string? RefOperand(string token) =>
        token.Contains("..", StringComparison.Ordinal) || token.StartsWith("HEAD", StringComparison.Ordinal) ? token : null;

    private static string? Prefixed(string token, string prefix) =>
        token.StartsWith(prefix, StringComparison.Ordinal) && token.Length > prefix.Length ? token[prefix.Length..] : null;

    private static bool IsSha(string token) =>
        token.Length is >= 7 and <= 40 && !token.AsSpan().ContainsAnyExcept(HexDigits);

    private static string[] Tokenized(string text)
    {
        var tokens = Words(text);
        var start = 0;

        while (start < tokens.Length)
        {
            var bare = Bare(tokens[start]);

            if (bare.Length is 0 || IsAssignment(bare))
            {
                start++;

                continue;
            }

            var redirect = RedirectSpan(tokens, start, bare);

            if (redirect is 0)
                break;

            start += redirect;
        }

        if (start >= tokens.Length)
            return [];

        var command = new string[tokens.Length - start];

        for (var index = 0; index < command.Length; index++)
            command[index] = Bare(tokens[start + index]);

        return command;
    }

    private static string Substituted(string segment)
    {
        if (!segment.Contains("$(", StringComparison.Ordinal))
            return segment;

        var masked = segment.ToCharArray();
        var depth = 0;

        for (var index = 0; index < masked.Length; index++)
            depth = Masking(masked, index, depth);

        return new string(masked);
    }

    private static int Masking(char[] masked, int index, int depth)
    {
        if (depth is 0)
            return Opens(masked, index) ? Started(masked, index) : 0;

        var next = depth + (masked[index] is '(' ? 1 : masked[index] is ')' ? -1 : 0);

        masked[index] = ' ';

        return next;
    }

    private static bool Opens(char[] masked, int index) =>
        masked[index] is '$' && index + 1 < masked.Length && masked[index + 1] is '(';

    private static int Started(char[] masked, int index)
    {
        masked[index] = ' ';
        masked[index + 1] = ' ';

        return 1;
    }

    private static string Redirections(string command)
    {
        if (command.AsSpan().IndexOfAny('>', '<') < 0)
            return command;

        var masked = command.ToCharArray();

        MaskRedirections(masked);

        return new string(masked);
    }

    private static void MaskDuplication(char[] masked, int index)
    {
        if (masked[index] is not '>' || masked[index + 1] is not '&' || !char.IsAsciiDigit(masked[index + 2]))
            return;

        masked[index] = 'x';
        masked[index + 1] = 'x';
        masked[index + 2] = 'x';

        if (index > 0 && char.IsAsciiDigit(masked[index - 1]))
            masked[index - 1] = 'x';
    }

    private static string? Contained(string token, string previous) =>
            previous is "-S" ? token : Prefixed(token, "-S");

    private static string? Messaged(string token, string previous) =>
            previous is "--grep" ? token : Prefixed(token, "--grep=");

    private static bool Operanded(string segment)
    {
        var command = Command(segment);
        var name = command.Length > 0 ? Path.GetFileNameWithoutExtension(command[0]) : string.Empty;
        var listing = ListCommands.Contains(name, StringComparer.OrdinalIgnoreCase);
        var patterns = PatternCommands.Contains(name, StringComparer.OrdinalIgnoreCase) ? 1 : 0;

        for (var index = 1; index < command.Length; index++)
        {
            if (command[index].StartsWith('-') || IsCount(command[index]) || patterns-- > 0)
                continue;

            if (listing || IsPathLike(command[index]))
                return true;
        }

        return false;
    }

    private static bool IsCount(string token) => token.Length > 0 && !token.AsSpan().ContainsAnyExcept(Digits);

    private static readonly SearchValues<char> Digits = SearchValues.Create("0123456789");

    private static bool IsPathLike(string token) => PathShaped(token);

    private static bool HasExtension(ReadOnlySpan<char> token)
    {
        var dot = token.LastIndexOf('.');

        if (dot <= 0 || dot == token.Length - 1)
            return false;

        var suffix = token[(dot + 1)..];

        return suffix.Length <= 4 && !suffix.ContainsAnyExcept(Letters);
    }

    private static readonly SearchValues<char> Letters = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ");

    private static GuardVerdict Direct(Stage stage, string? cwd, bool compound, string unfenceable)
    {
        var segment = stage.Text;

        if (Replaced(segment, cwd) is { } subcommand && !Digested(subcommand, stage.Feeds))
        {
            return new GuardVerdict(
                true,
                BuildReason(segment, subcommand) + Nothing(compound, unfenceable),
                BuildRouting(subcommand, segment),
                BuildReplacement(Diffing(subcommand, segment)));
        }

        if (EditedSource(segment, cwd) is { } edited)
            return ShellEdit(segment.Trim(), TreeRelative(edited, cwd), compound, unfenceable);

        if (!Denies(segment, cwd, stage.Fed, stage.Adrift))
            return Allowance(segment, cwd) is { } allowance ? Allowed with { Allowance = allowance } : Allowed;

        return Refusal(segment, cwd, compound, unfenceable);
    }

    private static readonly string[] PatternCommands = ["grep", "rg", "egrep", "fgrep", "findstr", "select-string", "sls", "awk", "sed"];

    private static bool Unlooped(string[] segments)
    {
        var closed = Array.FindLastIndex(segments, Closes);

        if (closed < 0)
            return false;

        for (var index = closed + 1; index < segments.Length; index++)
        {
            if (IsSleepCall(segments[index]))
                return true;
        }

        return false;
    }

    private static bool Closes(string segment) =>
        Array.Exists(Tokens(segment), token => string.Equals(Bare(token), "done", StringComparison.OrdinalIgnoreCase));

    private static GuardVerdict Unreplaced(string? allowance) => allowance is null ? Allowed : Allowed with { Allowance = allowance };

    private static string? Allowance(string segment, string? cwd) => Replaceable(segment)
        ? IsDotNetTree(cwd) ? "no-tool " + Head(segment) : "cwd-not-dotnet"
        : null;

    private static bool Replaceable(string segment) =>
        IsTextRead(segment)
        || segment.TrimStart().StartsWith("git ", StringComparison.Ordinal)
        || segment.TrimStart().StartsWith("dotnet ", StringComparison.Ordinal);

    private static string Head(string segment)
    {
        var trimmed = segment.AsSpan().Trim();
        var first = trimmed.IndexOf(' ');

        if (first < 0)
            return trimmed.ToString();

        var command = trimmed[..first];

        if (!command.StartsWith("git", StringComparison.Ordinal) && !command.StartsWith("dotnet", StringComparison.Ordinal))
            return command.ToString();

        var rest = trimmed[(first + 1)..].TrimStart();
        var second = rest.IndexOf(' ');

        return string.Concat(command, " ", second < 0 ? rest : rest[..second]);
    }

    private static List<string> PathOperands(string segment)
    {
        var command = Command(segment);
        var operands = new List<string>(command.Length);
        var patterned = Patterned(command);
        var patterns = patterned && !ScriptFlagged(command) ? 1 : 0;

        for (var index = 1; index < command.Length; index++)
            index += Scanned(command, index, patterned, ref patterns, operands);

        return operands;
    }

    private static int Scanned(string[] command, int index, bool patterned, ref int patterns, List<string> operands)
    {
        var token = command[index];

        if (RedirectOperatorLength(token) is > 0 and var length)
            return Redirected(command, index, length, operands);

        if ((patterned && IsSeparatedScriptFlag(token)) || IsFindPattern(command[0], token))
            return 1;

        if (Positional(token) && patterns-- <= 0)
            PathExpansions(token, operands);

        return 0;
    }

    private static bool Positional(string token) => !token.StartsWith('-') && !IsCount(token);

    private static int Redirected(string[] command, int index, int length, List<string> operands)
    {
        var attached = command[index].Length > length;
        var target = attached ? command[index].AsSpan(length).Trim(Wrappers) : Following(command, index);

        if (Reached(target))
            operands.Add(target.ToString());

        return attached ? 0 : 1;
    }

    private static ReadOnlySpan<char> Following(string[] command, int index) =>
        index + 1 < command.Length ? command[index + 1] : [];

    private static bool Reached(ReadOnlySpan<char> target) =>
        target is not ([] or ['&', ..]) && PathShaped(target) && !Sunk(target);

    private static bool PathShaped(ReadOnlySpan<char> token) => token.ContainsAny(PathMarks) || HasExtension(token);

    private static bool Sunk(ReadOnlySpan<char> target)
    {
        foreach (var sink in Sinks)
        {
            if (target.Equals(sink, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool Patterned(string[] command)
    {
        var name = command.Length > 0 ? Path.GetFileNameWithoutExtension(command[0].AsSpan()) : [];

        foreach (var pattern in PatternCommands)
        {
            if (name.Equals(pattern, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool OutsideTree(string segment, string? cwd, bool adrift = false)
    {
        if (Marker(cwd) is not { } marker || Path.GetDirectoryName(marker) is not { Length: > 0 } root)
            return false;

        var operands = PathOperands(segment);

        return operands.Count > 0 && !operands.Exists(operand => Proven(root, operand, adrift));
    }

    private static readonly string[] PowerShellHosts = ["powershell", "pwsh"];

    private static bool IsPowerShellHost(string token) =>
        PowerShellHosts.Contains(Path.GetFileNameWithoutExtension(Bare(token)), StringComparer.OrdinalIgnoreCase);

    private static bool HostedSleep(string command)
    {
        var tokens = Tokens(command);

        return Array.Exists(tokens, IsPowerShellHost)
            && Array.Exists(tokens, SleepToken)
            && !Array.Exists(tokens, token => LoopKeywords.Contains(Bare(token), StringComparer.OrdinalIgnoreCase));
    }

    private static GuardVerdict Polling() => Allowed with
    {
        Reason = "TerseSharp guard: background work re-invokes you when it finishes, so reading its output to WAIT buys nothing the notification does not already deliver. Measured over one week: 272 calls, 22.5 h of wall clock - 29.7% of ALL tool time - p50 230 s, p90 and p99 both pinned at the 600 s ceiling. A status check AFTER a completion notification is legitimate and this call is allowed; waiting on one is not - end the turn instead, because stopping is free and waiting is billed.",
    };

    private static JsonObject StandingDown(GuardVerdict verdict) => new()
    {
        ["hookEventName"] = "PreToolUse",
        ["additionalContext"] = verdict.Reason,
    };

    private static bool Inside(string root, string operand)
    {
        var path = Expanded(operand);

        if (IsGitInternal(path))
            return false;

        if (OperatingSystem.IsWindows() && path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal))
            return PosixOnWindows(BraceExpansion.Climbed(path)) is { } native && PathBoundary.Contains(root, native);

        return !Path.IsPathFullyQualified(path) || PathBoundary.Contains(root, path);
    }

    private static string Expanded(string operand)
    {
        var span = operand.AsSpan();
        var rest = span switch
        {
            ['~'] => 1,
            ['~', '/' or '\\', ..] => 2,
            ['$', '{', 'H', 'O', 'M', 'E', '}'] => 7,
            ['$', '{', 'H', 'O', 'M', 'E', '}', '/' or '\\', ..] => 8,
            ['$', 'H', 'O', 'M', 'E'] => 5,
            ['$', 'H', 'O', 'M', 'E', '/' or '\\', ..] => 6,
            _ => -1,
        };

        return rest < 0
            ? operand
            : Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).AsSpan(), span[rest..]);
    }

    private static bool SleepToken(string token) =>
        IsSleep(token) && Bare(token).AsSpan().IndexOfAny('/', '\\', '.') < 0;

    private static void MaskRedirect(char[] masked, int index)
    {
        if (masked[index] is not ('>' or '<'))
            return;

        var end = index;

        if (masked[index] is '>' && end + 1 < masked.Length && masked[end + 1] is '>')
            end++;

        if (masked[index] is '<' && end + 1 < masked.Length && masked[end + 1] is '<' or '>')
            return;

        if (!TargetFollows(masked, end + 1))
            return;

        if (index > 0 && char.IsAsciiDigit(masked[index - 1]) && (index is 1 || char.IsWhiteSpace(masked[index - 2])))
            masked[index - 1] = 'x';

        for (var position = index; position <= end; position++)
            masked[position] = 'x';
    }

    private static bool TargetFollows(char[] masked, int start)
    {
        var position = start;

        while (position < masked.Length && masked[position] is ' ' or '\t')
            position++;

        return position < masked.Length
            && !char.IsWhiteSpace(masked[position])
            && masked[position] is not ('&' or '|' or ';' or '(' or ')' or '{' or '}' or '`' or '<' or '>' or '$' or '#' or '\\');
    }

    private static void MaskRedirections(char[] masked)
    {
        for (var index = 0; index + 2 < masked.Length; index++)
            MaskDuplication(masked, index);

        for (var index = 0; index < masked.Length; index++)
            MaskRedirect(masked, index);
    }

    private static int RedirectSpan(string[] tokens, int start, string bare)
    {
        var operatorLength = RedirectOperatorLength(bare);

        return operatorLength is 0 ? 0
            : bare.Length > operatorLength ? 1
            : start + 1 < tokens.Length ? 2
            : 1;
    }

    private static int RedirectOperatorLength(ReadOnlySpan<char> token)
    {
        var offset = 0;

        if (token.Length > 0 && token[0] is '&')
        {
            offset = 1;
        }
        else
        {
            while (offset < token.Length && char.IsAsciiDigit(token[offset]))
                offset++;
        }

        if (offset >= token.Length)
            return 0;

        return token[offset] switch
        {
            '<' => offset + Repeated(token[offset..], '<', 3),
            '>' when offset + 1 < token.Length && token[offset + 1] is '>' or '|' => offset + 2,
            '>' => offset + 1,
            _ => 0,
        };
    }

    private static int Repeated(ReadOnlySpan<char> token, char symbol, int most)
    {
        var length = 0;

        while (length < token.Length && length < most && token[length] == symbol)
            length++;

        return length;
    }

    private static bool RemoteTagListing(string[] tokens) =>
        Array.Exists(tokens, token => token is "--tags" or "-t")
        && !Array.Exists(tokens, token => token is "--heads" or "-h")
        && Subcommand(tokens, Array.IndexOf(tokens, "ls-remote") + 1) is null or "origin";

    private static readonly string[] Sinks = ["/dev/null", "nul", "/dev/stdout", "/dev/stderr", "$null"];

    private static bool Denies(string segment, string? cwd, bool fed, bool adrift = false) =>
        IsTextRead(segment)
        && !(fed && ReadsStdin(segment))
        && (Covered(segment) || (IsDotNetTree(cwd) && (Unbound(segment) || (Operanded(segment) && !OutsideTree(segment, cwd, adrift))) && !Unresolved(segment)));

    private static int Written(ReadOnlySpan<char> token)
    {
        var length = RedirectOperatorLength(token);

        return length > 0 && token[..length].Contains('>') ? length : 0;
    }

    private static string RedirectTarget(string segment)
    {
        var tokens = segment.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        for (var index = 0; index < tokens.Length; index++)
        {
            var length = Written(tokens[index].AsSpan());

            if (length is 0)
                continue;

            return Bare(tokens[index].Length > length
                ? tokens[index][length..]
                : index + 1 < tokens.Length ? tokens[index + 1] : string.Empty);
        }

        return string.Empty;
    }

    private static string? WriteTarget(string segment) =>
        RedirectTarget(segment) is { Length: > 0 } target
        && !Sinks.Contains(target, StringComparer.OrdinalIgnoreCase)
        && !Listing(segment)
        && PathOperands(segment) is [var only]
        && string.Equals(Unredirected(only), target, StringComparison.Ordinal)
            ? target
            : null;

    private static string ShellWriter(string target) => IsCSharp(target)
        ? "write_text(path, content, force=true) - a shell redirect rewrites the WHOLE file, which is exactly what write_text does, and it is compile-gated"
        : "write_text(path, content)";

    private static string ShellWriteRouting(string target) => Call("write_text", "path", target)
        + (IsCSharp(target) ? " force=true" : string.Empty)
        + " content=\"<the text you were redirecting>\"";

    private static string ShellWriteReason(string segment, string target) => string.Create(
        CultureInfo.InvariantCulture,
        $"TerseSharp guard: this Bash command WRITES '{Trim(target)}' - '{Trim(segment)}' redirects into it, so the replacement is a WRITE tool, not a read one. Use the terse-sharp MCP instead - {ShellWriter(target)}. Read the tool's remedy: line rather than falling back to a built-in.");

    private static bool Listing(string segment) =>
        ListCommands.Contains(
            Path.GetFileNameWithoutExtension(Command(segment).FirstOrDefault() ?? string.Empty),
            StringComparer.OrdinalIgnoreCase);

    private static string Unredirected(string operand)
    {
        var bare = Bare(operand);
        var length = Written(bare.AsSpan());

        return length > 0 && bare.Length > length ? Bare(bare[length..]) : bare;
    }

    private static string Diffing(string subcommand, string segment)
    {
        if (subcommand is not ("diff" or "diff-cached"))
            return subcommand;

        if (Counting(segment))
            return subcommand + "-counts";

        return Unmappable(segment) || Reshaped(segment) ? subcommand + "-text" : subcommand;
    }

    private static bool Unmappable(string segment) =>
        DiffPath(segment) is { } path
        && (IsDotFile(Path.GetFileName(path.AsSpan())) || NamesANonCSharpFile(Path.GetExtension(path.AsSpan())));

    private static string? DiffPath(string segment)
    {
        string? path = null;
        var separated = false;

        foreach (var token in Tokens(segment))
        {
            path ??= PathOperand(token, separated);
            separated |= token is "--";
        }

        return path;
    }

    private static bool NamesANonCSharpFile(ReadOnlySpan<char> extension) =>
        extension.Length is > 1 and <= 8
        && !extension[1..].ContainsAnyExcept(LowerAlphanumerics)
        && !extension.Equals(".cs", StringComparison.Ordinal);

    private static readonly SearchValues<char> LowerAlphanumerics = SearchValues.Create("abcdefghijklmnopqrstuvwxyz0123456789");

    private static bool IsDotFile(ReadOnlySpan<char> name) =>
        name.Length > 1 && name[0] is '.' && !name[1..].Contains('.');

    private static bool Counting(string segment)
    {
        var tokens = Tokens(segment);

        return !Array.Exists(
            tokens,
            token => token is "-p" or "-u" or "--patch"
                || token.StartsWith("-U", StringComparison.Ordinal)
                || token.StartsWith("--unified", StringComparison.Ordinal))
            && Array.Exists(
                tokens,
                token => token is "--numstat" or "--shortstat" or "--name-only" or "--name-status"
                    || token.StartsWith("--stat", StringComparison.Ordinal));
    }

    private static bool Framing(string pipeline)
    {
        var text = pipeline.AsSpan().TrimStart();
        var end = text.IndexOfAny(" \t");

        return text.IndexOfAny('|', '>') < 0 && (end < 0 ? text : text[..end]) is "echo" or "printf" or "true" or ":";
    }

    private readonly record struct Stage(string Text, bool Fed, string[]? Feeds = null, bool Adrift = false);

    private static Stage[] Stages(string command)
    {
        var masked = Masked(command);
        var stages = new List<Stage>();
        var start = 0;
        var index = 0;
        var fed = false;

        while (index < masked.Length)
        {
            if (Operator(masked.AsSpan(index)) is var width and > 0)
            {
                stages.Add(new Stage(command[start..index], fed));
                fed = width is 1 && masked[index] is '|';
                index += width;
                start = index;

                continue;
            }

            index++;
        }

        stages.Add(new Stage(command[start..], fed));
        stages.RemoveAll(stage => stage.Text.AsSpan().Trim().IsEmpty);

        return Plumbed(stages);
    }

    private static bool ReadsStdin(string segment)
    {
        if (segment.AsSpan().IndexOfAny('<', '>', '`') >= 0 || segment.Contains("$(", StringComparison.Ordinal))
            return false;

        var command = Tokenized(Masked(segment));
        var name = command.Length > 0 ? Path.GetFileNameWithoutExtension(command[0]) : string.Empty;

        if (name.Length is 0 || Programmable(name) || ListCommands.Contains(name, StringComparer.OrdinalIgnoreCase))
            return false;

        var patterns = PatternCommands.Contains(name, StringComparer.OrdinalIgnoreCase) ? 1 : 0;
        var grep = GrepCommands.Contains(name, StringComparer.OrdinalIgnoreCase);

        for (var index = 1; index < command.Length; index++)
        {
            var token = command[index];

            if (NamesAFile(token))
                return false;

            if (grep && Regexp(token))
            {
                patterns = 0;
                index++;

                continue;
            }

            if (token.StartsWith('-') || IsCount(token) || patterns-- > 0)
                continue;

            return false;
        }

        return true;
    }

    private static bool NamesAFile(string token) => token.StartsWith("--", StringComparison.Ordinal)
        ? token.Contains("recurs", StringComparison.Ordinal) || token.StartsWith("--file", StringComparison.Ordinal) || token.StartsWith("--dir", StringComparison.Ordinal)
        : token.StartsWith('-') && token.AsSpan(1).IndexOfAny("rRfd") >= 0;

    private static bool Programmable(string name) =>
        name.Equals("sed", StringComparison.OrdinalIgnoreCase) || name.Equals("awk", StringComparison.OrdinalIgnoreCase);

    private static readonly string[] GrepCommands = ["grep", "rg", "egrep", "fgrep"];

    private static bool Regexp(string token) => token is "-e" or "--regexp" or ['-', not '-', .., 'e'];

    private static readonly SearchValues<char> NameChars = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_");
    private static readonly SearchValues<char> Unassignable = SearchValues.Create(" \t|<>()&`$;");

    private static bool IsName(ReadOnlySpan<char> name) => name.Length > 0 && !char.IsAsciiDigit(name[0]) && !name.ContainsAnyExcept(NameChars);

    private static (Range Name, int Width) Reference(ReadOnlySpan<char> text)
    {
        if (text is not ['$', var next, ..])
            return (default, 0);

        if (next is '{')
            return text.IndexOf('}') is var close and > 2 ? (2..close, close + 1) : (default, 0);

        var length = text[1..].IndexOfAnyExcept(NameChars) is var stop and >= 0 ? stop : text.Length - 1;

        return length > 0 && !char.IsAsciiDigit(next) ? (1..(length + 1), length + 1) : (default, 0);
    }

    private static void Recorded(string statement, Dictionary<string, string> values, string? bindings = null)
    {
        var assignment = Declared(statement.AsSpan().Trim());
        var equals = assignment.IndexOf('=');

        if (equals <= 0 || !IsName(assignment[..equals]) || Masked(assignment.ToString()).AsSpan().IndexOfAny(Unassignable) >= 0)
            return;

        var name = assignment[..equals].ToString();
        var value = assignment[(equals + 1)..].Trim(Wrappers.AsSpan());

        if (Recordable(value) && (bindings is null || !Rebound(bindings, name)))
            values[name] = value.ToString();
    }

    private static string Filled(string text, Dictionary<string, string> values, string? command = null)
    {
        if (!text.Contains('$') || (values.Count is 0 && command is null))
            return text;

        var lookup = values.GetAlternateLookup<ReadOnlySpan<char>>();
        var builder = new StringBuilder(text.Length);
        var quote = '\0';

        for (var index = 0; index < text.Length; index++)
        {
            quote = Quote(quote, text[index]);
            var rest = text.AsSpan(index);
            var (name, width) = quote is '\'' ? (default(Range), 0) : Reference(rest);

            if (width > 0 && Value(rest[name], lookup, command) is { } value)
            {
                builder.Append(value);
                index += width - 1;

                continue;
            }

            builder.Append(text[index]);
        }

        return builder.ToString();
    }

    private static bool Sequential(string lead) => lead.AsSpan().Trim() is "" or ";" or "&&";

    private static string? Resolved(string command, string? bindings = null)
    {
        if (!command.Contains('$'))
            return null;

        var opened = Opened(command);
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var builder = new StringBuilder(command.Length);

        foreach (var pipeline in Pipelines(command[..opened]))
        {
            var text = Filled(pipeline.Text, values, command);

            builder.Append(pipeline.Lead).Append(text);

            if (Sequential(pipeline.Lead))
                Recorded(text, values, bindings);
        }

        var resolved = builder.Append(command.AsSpan(opened)).ToString();

        return resolved.Equals(command, StringComparison.Ordinal) ? null : resolved;
    }

    private static GuardVerdict Assigned(string command, string? cwd)
    {
        var verdict = Compound(command, cwd);

        if (Resolved(command) is not { } resolved)
            return verdict;

        var expanded = Compound(resolved, cwd);

        return (verdict.Denied, expanded.Denied) switch
        {
            (true, false) when Reassigned(Bodiless(command)) => Steadied(command, cwd) ?? verdict,
            (true, false) => expanded,
            (true, true) => Blocking(Stages(resolved), resolved, cwd, command),
            (false, true) when IntroducesSource(command, resolved) => Blocking(Stages(resolved), resolved, cwd, command),
            _ => verdict,
        };
    }

    private static bool Reassigned(string command)
    {
        for (var at = command.IndexOf('$', StringComparison.Ordinal); at >= 0; at = command.IndexOf('$', at + 1))
        {
            var rest = command.AsSpan(at);
            var (name, width) = Reference(rest);

            if (width > 0 && Rebound(command, rest[name].ToString()))
                return true;
        }

        return false;
    }

    private static bool NamesSource(string command)
    {
        foreach (var token in Tokenized(command))
        {
            foreach (var extension in Extensions)
            {
                if (token.AsSpan().TrimEnd(';').EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    private static bool IntroducesSource(string command, string resolved)
    {
        var after = Stages(resolved);
        var before = Stages(command);

        return after.Length != before.Length
            || after.Zip(before).Any(pair => NamesSource(pair.First.Text) && !NamesSource(pair.Second.Text));
    }

    private static string? StdoutFile(string segment)
    {
        var tokens = segment.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var quote = '\0';

        for (var index = 0; index < tokens.Length; index++)
        {
            var opened = quote;

            quote = Closed(quote, tokens[index]);

            if (opened is '\0' && StdoutWidth(tokens[index]) is > 0 and var width && StdoutTarget(tokens, index, width) is { } target)
                return target;
        }

        return null;
    }

    private static bool WritesSource(string target, string? cwd) =>
        IsDotNet(target) && TreeRoot(cwd) is { } root && Inside(root, target);

    private static string? TreeRoot(string? cwd) =>
        Marker(cwd) is { } marker && Path.GetDirectoryName(marker) is { Length: > 0 } root ? root : null;

    private static char Closed(char quote, string token)
    {
        foreach (var character in token)
            quote = Quote(quote, character);

        return quote;
    }

    private static string? StdoutTarget(string[] tokens, int index, int width)
    {
        var target = Bare(tokens[index].Length > width ? tokens[index][width..] : index + 1 < tokens.Length ? tokens[index + 1] : string.Empty);

        return target.Length > 0 && target[0] is not '&' && !Sinks.Contains(target, StringComparer.OrdinalIgnoreCase) ? target : null;
    }

    private static int StdoutWidth(ReadOnlySpan<char> token)
    {
        var length = RedirectOperatorLength(token);

        return length > 0 && token[..length] is ">" or ">>" or "1>" or "1>>" or "&>" or "&>>" ? length : 0;
    }

    private static bool Unserved(string[] tokens) =>
        Array.Exists(tokens, token => UnservedDiffFlags.Contains(token, StringComparer.Ordinal)
            || token.StartsWith("--word-diff", StringComparison.Ordinal)
            || token.StartsWith("--color-words", StringComparison.Ordinal));

    private static readonly string[] UnservedDiffFlags =
        ["-b", "--ignore-space-change", "--ignore-space-at-eol", "--ignore-cr-at-eol", "--ignore-blank-lines", "--check", "--binary", "--full-index"];

    private static string? Unified(string segment)
    {
        foreach (var token in segment.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var value = token.StartsWith("--unified=", StringComparison.Ordinal) ? token.AsSpan(10)
                : token.StartsWith("-U", StringComparison.Ordinal) ? token.AsSpan(2)
                : [];

            if (!value.IsEmpty && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var lines))
                return lines.ToString(CultureInfo.InvariantCulture);
        }

        return null;
    }

    private static bool Reshaped(string segment) =>
            Array.Exists(Tokens(segment), token => token is "-w" or "--ignore-all-space") || Unified(segment) is not null;

    private static bool IsGitInternal(string path)
    {
        foreach (var part in path.AsSpan().SplitAny(PathSeparators))
        {
            if (path.AsSpan(part).SequenceEqual(".git"))
                return true;
        }

        return false;
    }

    private static string? PosixOnWindows(string path) => path.AsSpan() switch
    {
        ['/', 't', 'm', 'p'] => Path.GetTempPath(),
        ['/', 't', 'm', 'p', '/', .. var rest] => Path.Join(Path.GetTempPath(), rest),
        ['/', var drive] when char.IsAsciiLetter(drive) => drive + @":\",
        ['/', var drive, '/', .. var rest] when char.IsAsciiLetter(drive) => Path.Join(drive + @":\", rest),
        _ => null,
    };

    private static readonly char[] PathSeparators = ['/', '\\'];

    private readonly record struct Heredoc(int Delimited, int Lined, int Closed);

    private static readonly SearchValues<char> Unfollowable = SearchValues.Create("(){}`<\\");
    private static readonly SearchValues<char> QuotedUnliteral = SearchValues.Create("$`\\\"");
    private static readonly SearchValues<char> BareUnliteral = SearchValues.Create("$`\\\"'*?[ \t{}");
    private static readonly SearchValues<char> Unsealable = SearchValues.Create("<'\"\\;&|");
    private static readonly string[] ShellHosts = ["bash", "sh", "zsh", "dash", "ksh", "pwsh", "powershell", "cmd", "source", "eval"];

    private static List<Judgement> Judging(List<Pipeline> written, string command, string? cwd)
    {
        var directories = Directories(command, cwd, written.Count);
        var judged = new List<Judgement>(written.Count);

        for (var index = 0; index < written.Count; index++)
        {
            var directory = directories is null ? new StageDirectory(cwd, false) : directories[index];

            judged.Add(new Judgement(written[index], Judged(written[index].Text, directory.Here, directory.Adrift)));
        }

        return judged;
    }

    private static bool Unsplittable(List<Judgement> kept, List<Judgement> dropped) =>
        dropped.Count is 0
        || kept.TrueForAll(entry => Framing(entry.Pipeline.Text))
        || dropped.Exists(entry => entry.Pipeline.Text.Contains("<<", StringComparison.Ordinal));

    private static bool Leads(ReadOnlySpan<char> word) => word is "do" or "then" or "else" or "elif" or "if" or "while" or "until" or "!";

    private static string Unkeyworded(string segment)
    {
        var rest = segment.AsSpan().TrimStart();
        var stripped = false;

        while (rest.IndexOfAny(' ', '\t') is var gap and > 0 && Leads(rest[..gap]))
        {
            rest = rest[gap..].TrimStart();
            stripped = true;
        }

        return stripped ? rest.ToString() : segment;
    }

    private static Stage[] Detached(Stage[] stages)
    {
        var detached = new List<Stage>(stages.Length);

        foreach (var stage in stages)
            Backgrounds(stage, detached);

        detached.RemoveAll(stage => stage.Text.AsSpan().Trim().IsEmpty);

        return [.. detached];
    }

    private static void Backgrounds(Stage stage, List<Stage> detached)
    {
        var masked = stage.Text.Contains('&') ? Masked(stage.Text) : string.Empty;
        var start = 0;
        var fed = stage.Fed;

        for (var index = masked.IndexOf('&'); index >= 0; index = masked.IndexOf('&', index + 1))
        {
            detached.Add(new Stage(stage.Text[start..index], fed));
            start = index + 1;
            fed = false;
        }

        detached.Add(new Stage(stage.Text[start..], fed, stage.Feeds));
    }

    private static bool Followable(string command)
    {
        var masked = Masked(command).AsSpan();

        return masked.IndexOfAny(Unfollowable) < 0 && !Backgrounded(masked);
    }

    private static StageDirectory[]? Directories(string command, string? cwd, int count)
    {
        if (!Followable(Bodiless(command)))
            return null;

        var walked = Walked(command, cwd);

        if (walked.Count == count)
            return [.. walked.Select(step => step.Directory)];

        var staged = walked.SelectMany(step => Enumerable.Repeat(step.Directory, step.Stages)).ToArray();

        return staged.Length == count ? staged : null;
    }

    private static List<(StageDirectory Directory, int Stages)> Walked(string command, string? cwd)
    {
        var directories = new List<(StageDirectory Directory, int Stages)>();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var (here, conditional) = (new StageDirectory(cwd, false), false);

        foreach (var pipeline in Pipelines(command).FindAll(static pipeline => !pipeline.Text.AsSpan().IsWhiteSpace()))
        {
            var anded = pipeline.Lead.AsSpan().Trim() is "&&";
            var current = !anded && conditional ? new StageDirectory(cwd, false) : here;
            var stages = Stages(pipeline.Text);
            var entered = Entering(pipeline, stages) is { } step ? Entered(Remembered(step, values), current, cwd) : current;

            directories.Add((current, stages.Length));
            (here, conditional) = Walking(entered, current, conditional && anded, anded);
        }

        return directories;
    }

    private static (string? Here, bool Conditional) Stepped(string? entered, string? current, bool carried, bool anded) =>
        string.Equals(entered, current, StringComparison.Ordinal) ? (current, carried) : (entered, carried || anded);

    private static StageDirectory Entered(string statement, StageDirectory current, string? origin)
    {
        var trimmed = statement.AsSpan().Trim();
        var gap = trimmed.IndexOfAny(' ', '\t');
        var verb = gap < 0 ? trimmed : trimmed[..gap];
        var operand = gap < 0 ? "~" : Destination(trimmed[gap..]);

        return verb switch
        {
            "popd" => new(origin, false),
            "pushd" when gap < 0 => new(origin, false),
            "cd" or "pushd" when Literal(operand) is { } target => new(Located(current.Here, target) ?? current.Here, current.Adrift && !Path.IsPathRooted(Expanded(target))),
            "cd" or "pushd" => new(origin, operand.ContainsAny(Expansions)),
            _ => current,
        };
    }

    private static string? Literal(ReadOnlySpan<char> operand) => operand switch
    {
        ['\'', .. var inner, '\''] when !inner.Contains('\'') => inner.ToString(),
        ['"', .. var inner, '"'] when !inner.ContainsAny(QuotedUnliteral) => inner.ToString(),
        [] or ['-', ..] => null,
        _ when !operand.ContainsAny(BareUnliteral) => operand.ToString(),
        _ => null,
    };

    private static string? Located(string? here, string target)
    {
        var expanded = Expanded(target);
        var native = OperatingSystem.IsWindows() && expanded.StartsWith('/') && !expanded.StartsWith("//", StringComparison.Ordinal)
            ? PosixOnWindows(expanded)
            : expanded;

        return native is null ? null : Under(here is { Length: > 0 } ? here : Environment.CurrentDirectory, native);
    }

    private static string Sealed(string command)
    {
        if (!command.Contains('$') && !command.Contains("<<", StringComparison.Ordinal))
            return Masked(command);

        var masked = Masked(Bodiless(command)).ToCharArray();
        var index = 0;

        while (index < masked.Length)
            index += Opaque(masked, index);

        return new string(masked);
    }

    private static int Opaque(char[] masked, int index)
    {
        if (masked[index] is not '$')
            return 1;

        var text = masked.AsSpan(index);
        var (name, width) = Reference(text);

        if (width is 0 || !IsName(text[name]) || Dynamic(text[name]))
            return 1;

        text[..width].Fill('x');

        return width;
    }

    private static string Bodiless(string command)
    {
        if (!command.Contains("<<", StringComparison.Ordinal))
            return command;

        var text = command.ToCharArray();
        var quote = '\0';

        for (var index = 0; index < text.Length; index++)
        {
            quote = Quote(quote, command[index]);

            if (quote is '\0' && Opening(command, index) is { } heredoc)
                index = Unbodied(text, index, heredoc);
        }

        return new string(text);
    }

    private static int Unbodied(char[] text, int index, Heredoc heredoc)
    {
        text.AsSpan(index, heredoc.Delimited - index).Fill('x');
        text.AsSpan(heredoc.Lined, heredoc.Closed - heredoc.Lined).Fill('x');

        return heredoc.Closed - 1;
    }

    private static Heredoc? Opening(string command, int index) =>
        command.AsSpan(index) is ['<', '<', not '<', ..] && (index is 0 || command[index - 1] is not '<')
            ? Sealable(command, index)
            : null;

    private static ReadOnlySpan<char> Delimiter(ReadOnlySpan<char> opener) =>
        opener is [var quote and ('\'' or '"'), .. var tail] && tail.IndexOf(quote) is var close and > 0 && IsName(tail[..close])
            ? tail[..close]
            : [];

    private static Heredoc? Sealable(string command, int index)
    {
        var rest = command.AsSpan(index + 2);
        var dashed = rest is ['-', ..];
        var delimiter = Delimiter(rest[(dashed ? 1 : 0)..].TrimStart(' '));
        var delimited = command.AsSpan().Overlaps(delimiter, out var offset) ? offset + delimiter.Length + 1 : -1;
        var lined = delimited < 0 ? -1 : command.IndexOf('\n', delimited);

        if (lined < 0 || Unsealed(command, index, delimited, lined))
            return null;

        var closed = Terminated(command, lined, delimiter, dashed);

        return closed > 0 && !Continued(command.AsSpan(closed)) ? new Heredoc(delimited, lined, closed) : null;
    }

    private static bool Unsealed(string command, int index, int delimited, int lined) =>
        command.AsSpan(delimited, lined - delimited).ContainsAny(Unsealable) || Hosted(command, index, lined);

    private static int Terminated(string command, int lined, ReadOnlySpan<char> delimiter, bool dashed)
    {
        for (var start = lined + 1; start <= command.Length; start = NextLine(command, start))
        {
            var stop = command.IndexOf('\n', start) is var end and >= 0 ? end : command.Length;
            var line = command.AsSpan(start, stop - start);

            if ((dashed ? line.TrimStart('\t') : line).SequenceEqual(delimiter))
                return stop;
        }

        return -1;
    }

    private static int NextLine(string command, int start) =>
        command.IndexOf('\n', start) is var end and >= 0 ? end + 1 : command.Length + 1;

    private static bool Continued(ReadOnlySpan<char> rest) => rest.TrimStart(" \t\r\n") is ['&' or '|' or ';', ..];

    private static bool Hosted(string command, int index, int lined) =>
        Shelled(command[(command.LastIndexOf('\n', index) + 1)..lined]);

    private static int Opened(string command)
    {
        var masked = Masked(command);
        var heredoc = masked.IndexOf("<<", StringComparison.Ordinal);
        var lined = heredoc < 0 ? -1 : masked.IndexOf('\n', heredoc);

        return lined < 0 ? command.Length : lined;
    }

    private static GuardVerdict Unrolling(string command, string? cwd, bool environed = false)
    {
        var verdict = Assigned(command, cwd);

        if (Unrolled(command, Joined) is not { } unrolled)
            return verdict;

        if (!environed && Spelled(command, cwd) is { } literal)
            return literal;

        if (verdict.Denied)
            return Looped(command, cwd) ?? verdict;

        var looped = Blocking(Stages(unrolled), unrolled, cwd, command);

        return Iterating(command, cwd, verdict) ?? (looped.Denied ? looped : Spread(command, cwd) ?? verdict);
    }

    private static readonly SearchValues<char> Unlisted = SearchValues.Create("$`()<>");

    private static bool Bound(string command) =>
        Resolved(command) is null && OnlyLooped(command) && Pipelines(command).TrueForAll(pipeline => Enumerated(pipeline.Text, command));

    private static readonly SearchValues<char> NameCharacters = SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_");

    private static bool OnlyLooped(string command)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var pipeline in Pipelines(command))
        {
            if (Tokenized(Unkeyworded(pipeline.Text)) is ["for", var name, "in", ..])
                names.Add(name);
        }

        var looped = names.GetAlternateLookup<ReadOnlySpan<char>>();

        for (var at = command.IndexOf('$', StringComparison.Ordinal); at >= 0; at = command.IndexOf('$', at + 1))
        {
            if (!looped.Contains(Expanded(command.AsSpan(at + 1))))
                return false;
        }

        return true;
    }

    private static ReadOnlySpan<char> Expanded(ReadOnlySpan<char> after)
    {
        var text = after is ['{', .. var rest] ? rest : after;
        var end = text.IndexOfAnyExcept(NameCharacters);

        return end < 0 ? text : text[..end];
    }

    private static bool Enumerated(string pipeline, string command) =>
        Tokenized(Unkeyworded(pipeline)) is not ["for", var name, "in", .. var words]
            || (!Array.Exists(words, word => word.AsSpan().ContainsAny(Unlisted)) && !Rebound(command, name));

    private static bool Rebound(string command, string name)
    {
        var bound = 0;

        for (var at = command.IndexOf(name, StringComparison.Ordinal); at >= 0; at = command.IndexOf(name, at + name.Length, StringComparison.Ordinal))
        {
            if (Binds(command, at, name.Length))
                bound++;
        }

        return bound > 1 || Sources(command);
    }

    private static bool Inert(ReadOnlySpan<char> before) => before is [.., '$' or '-'] or [.., '$', '{'];

    private static string? Unrolled(string command, int pass)
    {
        if (!command.Contains('$'))
            return null;

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var builder = new StringBuilder(command.Length);
        var remaining = false;

        foreach (var pipeline in Pipelines(command))
        {
            var text = Filled(pipeline.Text, values);

            builder.Append(pipeline.Lead).Append(text);
            remaining |= Iterated(text, values, pass);
        }

        return values.Count > 0 && remaining && builder.ToString() is var unrolled && !unrolled.Equals(command, StringComparison.Ordinal)
            ? unrolled
            : null;
    }

    private static bool Iterated(string statement, Dictionary<string, string> values, int pass)
    {
        if (Tokenized(Unkeyworded(statement)) is not ["for", var name, "in", .. var words] || words.Length is 0 || !IsName(name))
            return false;

        values[name] = pass < 0 ? string.Join(' ', words) : words[Math.Min(pass, words.Length - 1)];

        return pass < words.Length;
    }

    private static string InTree(string target) => string.Create(
        CultureInfo.InvariantCulture,
        $"TerseSharp guard: Bash on '{Trim(target)}' names a path judged inside the .NET tree, which the terse-sharp MCP serves - {BashRouting(target)}. Read the tool's remedy: line rather than falling back to a built-in.");

    private static bool Dynamic(ReadOnlySpan<char> name) =>
            name is "_" or "LINENO" or "PIPESTATUS" or "BASH_COMMAND" or "BASH_LINENO" or "SECONDS" or "RANDOM";

    private static readonly SearchValues<char> QuotedEscapable = SearchValues.Create("\"`\\$\r\n");

    private static bool Escapes(char quote, char next) => quote is '"' ? QuotedEscapable.Contains(next) : Escapable.Contains(next);

    private static readonly SearchValues<char> RevisionStops = SearchValues.Create("} \t\r\n;&|<>(){$`\"',");

    private static string Revisions(string text)
    {
        if (!text.Contains("@{", StringComparison.Ordinal))
            return text;

        var masked = text.ToCharArray();

        MaskRevisions(masked);

        return new string(masked);
    }

    private static void MaskRevisions(char[] masked)
    {
        var index = masked.AsSpan().IndexOf("@{");

        while (index >= 0)
        {
            if (RevisionClose(masked.AsSpan(index + 2)) is var close and > 0)
                masked.AsSpan(index + 1, close + 2).Fill('x');

            var next = masked.AsSpan(index + 2).IndexOf("@{");

            index = next < 0 ? -1 : index + 2 + next;
        }
    }

    private static int RevisionClose(ReadOnlySpan<char> rest)
    {
        var close = rest.IndexOfAny(RevisionStops);

        return close > 0 && rest[close] is '}' && !rest[..close].Contains("..", StringComparison.Ordinal) ? close : -1;
    }

    private static Stage[] Plumbed(List<Stage> stages)
    {
        for (var index = stages.Count - 2; index >= 0; index--)
        {
            if (stages[index + 1] is { Fed: true } next)
                stages[index] = stages[index] with { Feeds = [next.Text, .. next.Feeds ?? []] };
        }

        return [.. stages];
    }

    private static readonly string[] ByteDigests = ["cksum", "b2sum", "md5sum", "shasum", "sha1sum", "sha224sum", "sha256sum", "sha384sum", "sha512sum"];

    private static bool Digested(string subcommand, string[]? feeds)
    {
        if (subcommand is not "show-file" || feeds is null)
            return false;

        var digest = Array.FindIndex(feeds, feed => Digests(Command(feed)));

        return digest >= 0 && Array.TrueForAll(feeds[..digest], IsStdoutFilter);
    }

    private static readonly string[] StdoutFilters = ["sed", "tr", "cut", "sort", "uniq", "iconv", "dos2unix", "unix2dos"];

    private static bool IsStdoutFilter(string stage) =>
        Command(stage) is [var driver, ..] && StdoutFilters.Contains(Driver(driver), StringComparer.Ordinal) && WritesNoWhereElse(stage);

    private static bool WritesNoWhereElse(string stage) =>
        !stage.Contains('>', StringComparison.Ordinal) && !stage.Contains("/dev/", StringComparison.Ordinal);

    private static bool Digests(string[] tokens) => tokens switch
    {
        [var driver, .. var rest] when Driver(driver) is "cmp" => Array.TrueForAll(rest, Quiet),
        [var driver, ..] when ByteDigests.Contains(Driver(driver), StringComparer.Ordinal) => true,
        [var driver, "hash-object", ..] => Driver(driver) is "git" && tokens.Contains("--stdin", StringComparer.Ordinal),
        _ => false,
    };

    private static string Driver(string token) => Path.GetFileNameWithoutExtension(token);

    private static bool Quiet(string token) => !token.StartsWith('-') || token is "-" or "-s" or "--quiet" or "--silent";

    private static bool ScriptFlagged(string[] command)
    {
        for (var index = 1; index < command.Length; index++)
        {
            if (IsScriptFlag(command[index]))
                return true;
        }

        return false;
    }

    private static bool IsScriptFlag(string token) => token switch
    {
        _ when IsSeparatedScriptFlag(token) => true,
        ['-', 'e' or 'f', _, ..] => true,
        _ => token.StartsWith("--regexp=", StringComparison.Ordinal) || token.StartsWith("--expression=", StringComparison.Ordinal) || token.StartsWith("--file=", StringComparison.Ordinal),
    };

    private static bool IsSeparatedScriptFlag(string token) => token is "-e" or "-f" or "--regexp" or "--expression" or "--file";

    private static bool Proven(string root, string operand, bool adrift) =>
        Inside(root, operand) && (!adrift || Path.IsPathRooted(Expanded(operand)));

    private static string Remembered(Pipeline pipeline, Dictionary<string, string> values)
    {
        var text = Filled(pipeline.Text, values);

        if (Sequential(pipeline.Lead))
            Recorded(text, values);

        return text;
    }

    private static (StageDirectory Here, bool Conditional) Walking(StageDirectory entered, StageDirectory current, bool carried, bool anded)
    {
        var (here, conditional) = Stepped(entered.Here, current.Here, carried, anded);

        return (entered with { Here = here }, conditional || (here is { Length: > 0 } && !Directory.Exists(here)));
    }

    private readonly record struct StageDirectory(string? Here, bool Adrift);

    private static readonly SearchValues<char> Expansions = SearchValues.Create("$`");
    private const string AndChain = "an '&&' chain, which gates every link on the one before it, so stripping one link would change what runs and what the exit code means";
    private static readonly string[] ReadCommands =
    [
        "git", "cat", "head", "tail", "grep", "rg", "ls", "dir", "tree", "wc", "nl", "type", "findstr",
        "get-content", "gc", "select-string", "sls", "get-childitem", "gci",
    ];

    private static GuardVerdict? Trailing(string command, string? cwd)
    {
        if (!AndedOrPiped(command))
            return null;

        var judged = Judging(Pipelines(command).FindAll(static pipeline => !pipeline.Text.AsSpan().IsWhiteSpace()), command, cwd);
        var first = judged.FindIndex(entry => entry.Verdict.Denied);

        if (first <= 0)
            return null;

        var kept = judged.GetRange(0, first);
        var dropped = judged.GetRange(first, judged.Count - first);

        return Settled(kept, dropped)
            ? dropped[0].Verdict with { Reason = Suffixed(dropped, judged.Count), Routing = Routes(dropped), Rewrite = Rejoined(kept.ConvertAll(entry => entry.Pipeline)) }
            : null;
    }

    private static bool Settled(List<Judgement> kept, List<Judgement> dropped) =>
        dropped.TrueForAll(Strippable) && Working(kept) && !Unsplittable(kept, dropped);

    private static bool Strippable(Judgement entry) => entry.Verdict.Denied && Drained(entry.Pipeline.Text);

    private static bool Working(List<Judgement> kept) =>
        kept.Exists(entry => !Idle(entry.Pipeline.Text)) && !kept.Exists(entry => IsSleepCall(entry.Pipeline.Text));

    private static bool Idle(string pipeline) => Framing(pipeline) || Moving(pipeline);

    private static bool ReadOnly(string pipeline)
    {
        if (pipeline.AsSpan().IndexOfAny('<', '>') >= 0 || pipeline.Contains("--output", StringComparison.Ordinal))
            return false;

        var command = Command(pipeline);
        var driver = Path.GetFileNameWithoutExtension((command.FirstOrDefault() ?? string.Empty).AsSpan());

        return Reads(driver) && !(driver.Equals("tree", StringComparison.OrdinalIgnoreCase) && Array.Exists(command, OutputsTree));
    }

    private static bool Reads(ReadOnlySpan<char> driver)
    {
        foreach (var name in ReadCommands)
        {
            if (driver.Equals(name, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool Moving(string pipeline)
    {
        var text = pipeline.AsSpan().TrimStart();
        var end = text.IndexOfAny(' ', '\t');

        return (end < 0 ? text : text[..end]) is "cd" or "pushd";
    }

    private static string Suffixed(List<Judgement> dropped, int total)
    {
        var names = string.Join(" and ", dropped.ConvertAll(entry => "'" + entry.Pipeline.Text.Trim() + "'"));

        return string.Create(
            CultureInfo.InvariantCulture,
            $"TerseSharp guard: this '&&' chain RAN without its trailing read - {dropped.Count} of its {total} links were stripped off its end, {names}, because the terse-sharp MCP answers them. Nothing followed them, so every link that ran is still gated as you wrote it; the '&&' would have run the stripped reads only if every link before them succeeded, so make the calls below only if the command succeeded. Do not re-issue the quoted commands in Bash.");
    }

    private static string? Value(ReadOnlySpan<char> name, Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> assigned, string? command) =>
            assigned.TryGetValue(name, out var value) ? value : command is null ? null : Environmental(name, command);

    private static string? Environmental(ReadOnlySpan<char> name, string command)
    {
        if (!IsExportedName(name) || command.Contains(string.Concat(name, "="), StringComparison.Ordinal) || Rebinding(command, name.ToString()))
            return null;

        return Exported(name) is { } value && IsPlainPath(value) ? value.Replace('\\', '/') : null;
    }

    private static string? LoggedRevision(string[] tokens)
    {
        var arguments = tokens[(Array.IndexOf(tokens, "log") + 1)..];
        var revisions = Array.FindAll(arguments, IsRevision);
        var shaped = revisions.Length <= 1 && Array.TrueForAll(arguments, token => IsOneCommitStatFlag(token) || IsRevision(token));

        return shaped && arguments.Contains("--stat") && Array.Exists(arguments, token => token is "-1" or "-n1" or "--max-count=1")
            ? revisions is [var named] ? named : "HEAD"
            : null;
    }

    private static bool IsRevision(string token) => token switch
    {
        "HEAD" => true,
        ['H', 'E', 'A', 'D', '~' or '^', .. var steps] => !steps.AsSpan().ContainsAnyExcept(RevisionSteps),
        _ => IsSha(token),
    };

    private static readonly SearchValues<char> RevisionSteps = SearchValues.Create("0123456789~^");

    private static bool IsPlainPath(string value) =>
        value.Length > 0 && Path.IsPathFullyQualified(value) && value.AsSpan().IndexOfAny(UnplainPath) < 0;

    private static readonly SearchValues<char> UnplainPath = SearchValues.Create(" \t|<>()&`$;\"'");
    private static readonly SearchValues<char> ExportedNameChars = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_");

    private static bool IsExportedName(ReadOnlySpan<char> name) =>
        name is [>= 'A' and <= 'Z', _, ..] && !name.ContainsAnyExcept(ExportedNameChars) && name is not ("PWD" or "OLDPWD");

    private static bool IsOneCommitStatFlag(string token) => token is "--stat" or "--oneline" or "--no-color" or "-1" or "-n1" or "--max-count=1";

    private static readonly string[] MetadataCommands = ["ls", "dir", "tree", "get-childitem", "gci"];
    private static readonly SearchValues<char> PerlArguments = SearchValues.Create("0eEIlmMx");

    private static string? OutputFile(string[] tokens)
    {
        for (var index = 1; index < tokens.Length; index++)
        {
            if (tokens[index].StartsWith("--output=", StringComparison.Ordinal))
                return Bare(tokens[index][9..]);

            if (tokens[index] is "--output" && index + 1 < tokens.Length)
                return Bare(tokens[index + 1]);
        }

        return null;
    }

    private static bool OutputsTree(string token) => token is ['-', not '-', ..] && token.AsSpan(1).Contains('o');

    private static bool Metadata(string[] command)
    {
        var name = command.Length > 0 ? Path.GetFileNameWithoutExtension(command[0].AsSpan()) : [];

        if (name.Equals("wc", StringComparison.OrdinalIgnoreCase))
            return Array.Exists(command, token => token is "-c" or "--bytes");

        foreach (var listing in MetadataCommands)
        {
            if (name.Equals(listing, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool Unresolved(string segment) =>
        Metadata(Command(segment)) && SubstitutionOnly(Operands(segment));

    private static bool PerlInPlace(string token)
    {
        if (token is not ['-', not '-', ..])
            return false;

        var cluster = token.AsSpan(1);
        var stop = cluster.IndexOfAny(PerlArguments);

        return (stop < 0 ? cluster : cluster[..stop]).Contains('i');
    }

    private static string? SourceOperand(string[] command, string? cwd, bool scoped)
    {
        for (var index = 1; index < command.Length; index++)
        {
            var token = command[index];

            if (token is "-e" or "-E" or "--expression")
                index++;
            else if (!token.StartsWith('-') && (scoped ? WritesSource(token, cwd) : IsDotNet(token)))
                return token;
        }

        return null;
    }

    private static string? ScriptSource(string[] command, string flag, string? cwd)
    {
        var at = Array.IndexOf(command, flag);

        if (at < 1 || at + 1 >= command.Length)
            return null;

        foreach (var token in Tokens(command[at + 1]))
        {
            if (WritesSource(token, cwd))
                return token.TrimEnd('.', ':', ';');
        }

        return null;
    }

    private static readonly SearchValues<string> ScriptWriteMarkers = SearchValues.Create([".write_text(", ".write_bytes(", ".writelines(", "writeFile", "appendFile", "copyFile", "createWriteStream(", ".renameSync(", ".unlinkSync(", ".rmSync(", ".rmdirSync(", ".rmdir(", ".rm(", ".cpSync(", ".cp(", ".truncate(", ".truncateSync(", "shutil.copy", "shutil.move(", "shutil.rmtree(", "os.replace(", "os.remove(", ".unlink(", ".rename(", "O_WRONLY", "O_RDWR", "O_CREAT", "O_APPEND", "O_TRUNC"], StringComparison.Ordinal);

    private static bool ScriptWrites(string segment)
    {
        var script = segment.AsSpan();

        return script.ContainsAny(ScriptWriteMarkers) || WritesThroughStream(script) || CallWrites(script);
    }

    private static readonly SearchValues<char> ModeLetters = SearchValues.Create("rwxabtsU+");
    private static readonly SearchValues<char> WriteModeLetters = SearchValues.Create("wxa+");

    private static bool CallWrites(ReadOnlySpan<char> script) => OpensForWrite(script, "open(") || OpensForWrite(script, "openSync(") || ReplacesPath(script);

    private static bool WritesThroughStream(ReadOnlySpan<char> script)
    {
        var offset = 0;

        while (script[offset..].IndexOf(".write(", StringComparison.Ordinal) is var at and >= 0)
        {
            var before = script[..(offset + at)];

            if (!before.EndsWith("stdout", StringComparison.Ordinal) && !before.EndsWith("stderr", StringComparison.Ordinal))
                return true;

            offset += at + ".write(".Length;
        }

        return false;
    }

    private static bool StartsCall(ReadOnlySpan<char> before) => before.IsEmpty || !NameChars.Contains(before[^1]);

    private static bool OpensForWrite(ReadOnlySpan<char> script, string name)
    {
        var offset = 0;

        while (script[offset..].IndexOf(name, StringComparison.Ordinal) is var at and >= 0)
        {
            var before = script[..(offset + at)];
            offset += at + name.Length;

            if (StartsCall(before) && OpensWithWriteMode(script[offset..], before.EndsWith('.')))
                return true;
        }

        return false;
    }

    private static bool OpensWithWriteMode(ReadOnlySpan<char> call, bool method)
    {
        for (var index = 0; index < 4; index++)
        {
            var argument = ScriptArgument(call, index);
            var positional = index == 1 || (index == 0 && method);

            if (IsWriteMode(ModeValue(argument)) || (positional && IsWriteMode(argument)))
                return true;
        }

        return false;
    }

    private static bool IsPathArgument(ReadOnlySpan<char> argument) => !argument.IsWhiteSpace() && !argument.Contains('=');

    private static bool ReplacesPath(ReadOnlySpan<char> script)
    {
        var offset = 0;

        while (script[offset..].IndexOf(".replace(", StringComparison.Ordinal) is var at and >= 0)
        {
            offset += at + ".replace(".Length;
            var call = script[offset..];
            var end = ScriptArgumentEnd(call);

            if (call[end..] is [')', ..] && IsPathArgument(call[..end]))
                return true;
        }

        return false;
    }

    private static ReadOnlySpan<char> ModeValue(ReadOnlySpan<char> argument) =>
        argument.StartsWith("mode", StringComparison.Ordinal) && argument[4..].TrimStart() is ['=', .. var value] ? value.TrimStart() : [];

    private static bool IsWriteModeText(ReadOnlySpan<char> mode) =>
        mode.Length is >= 1 and <= 4 && !mode.ContainsAnyExcept(ModeLetters) && mode.ContainsAny(WriteModeLetters);

    private static bool IsWriteMode(ReadOnlySpan<char> literal) =>
        literal is ['\'' or '"' or '`', .. var mode, var close] && close == literal[0] && IsWriteModeText(mode);

    private static ReadOnlySpan<char> ScriptArgument(ReadOnlySpan<char> call, int index)
    {
        var rest = call;

        for (var skipped = 0; skipped < index; skipped++)
        {
            var end = ScriptArgumentEnd(rest);

            if (rest[end..] is not [',', ..])
                return [];

            rest = rest[(end + 1)..];
        }

        return rest[..ScriptArgumentEnd(rest)].Trim();
    }

    private static int ScriptArgumentEnd(ReadOnlySpan<char> call)
    {
        var (depth, quote) = (0, '\0');

        for (var at = 0; at < call.Length; at++)
        {
            var current = call[at];

            if (quote == '\0' && depth == 0 && current is ',' or ')' or ']' or '}')
                return at;

            (depth, quote) = (quote, current) switch
            {
                ('\0', '\'' or '"' or '`') => (depth, current),
                ('\0', '(' or '[' or '{') => (depth + 1, quote),
                ('\0', ')' or ']' or '}') => (depth - 1, quote),
                _ when current == quote => (depth, '\0'),
                _ => (depth, quote),
            };
        }

        return call.Length;
    }

    private static string? EditedSource(string segment, string? cwd)
    {
        var command = Command(segment);
        var name = command.Length > 0 ? Path.GetFileNameWithoutExtension(command[0].AsSpan()) : [];

        return name switch
        {
            "sed" when Rewrites("sed", command) => SourceOperand(command, cwd, false),
            "perl" when Array.Exists(command, PerlInPlace) => SourceOperand(command, cwd, true),
            "tee" => SourceOperand(command, cwd, true),
            "python" or "python3" or "py" when ScriptWrites(segment) => ScriptSource(command, "-c", cwd),
            "node" when ScriptWrites(segment) => ScriptSource(command, "-e", cwd) ?? ScriptSource(command, "--eval", cwd),
            _ => null,
        };
    }

    private static bool Overwrites(string segment)
    {
        var command = Command(segment);

        return command.Length > 0
            && Path.GetFileNameWithoutExtension(command[0].AsSpan()).Equals("tee", StringComparison.OrdinalIgnoreCase)
            && !Array.Exists(command, token => token is "-a" or "--append");
    }

    private static string ShellEditTool(string target) => IsCSharp(target) ? "edit_text" : EditTool(target);

    private static string ShellEditor(string target) => IsCSharp(target)
        ? "edit_text(path, edits=[{oldText, newText}], force=true) or write_text(path, content, force=true) - both are compile-gated and undo_last_change reverts them, which a shell edit skips"
        : ShellEditTool(target) + " or write_text(path, content)";

    private static string ShellEditReason(string segment, string target) => string.Create(
        CultureInfo.InvariantCulture,
        $"TerseSharp guard: this Bash command EDITS '{Trim(target)}' - '{Trim(segment)}' rewrites it from the shell, so the replacement is a WRITE tool, not a read one. Use the terse-sharp MCP instead - {ShellEditor(target)}. Read the tool's remedy: line rather than falling back to a built-in.");

    private static string ShellEditRouting(string segment, string target) => (Overwrites(segment), ShellEditTool(target)) switch
    {
        (true, _) => ShellWriteRouting(target),
        (_, "edit_text") => Call("edit_text", "path", target) + (IsCSharp(target) ? " force=true" : string.Empty) + " edits=[{oldText, newText}]",
        (_, var tool) => Call(tool, "path", target),
    };

    private static GuardVerdict ShellEdit(string segment, string target, bool compound, string unfenceable) => new(
        true,
        ShellEditReason(segment, target) + Price(compound) + Nothing(compound, unfenceable),
        ShellEditRouting(segment, target),
        ShellEditor(target));

    private static string TreeRelative(string target, string? cwd) =>
        Path.IsPathRooted(target) || cwd is not { Length: > 0 } || TreeRoot(cwd) is not { } root
            ? target
            : Path.GetRelativePath(root, Path.Combine(cwd, target)).Replace('\\', '/');

    private static bool InBody(string text, string command, string masked, ref int cursor)
    {
        var at = command.IndexOf(text, cursor, StringComparison.Ordinal);

        if (at < 0)
            return false;

        cursor = at + text.Length;

        return text.Length > 0 && masked.AsSpan(at, text.Length).IndexOfAnyExcept('x') < 0;
    }

    private static bool[] Embodied(Stage[] stages, string command)
    {
        var bodies = new bool[stages.Length];
        var masked = Bodiless(command);
        var cursor = 0;

        for (var index = 0; index < stages.Length && !ReferenceEquals(masked, command); index++)
            bodies[index] = InBody(stages[index].Text, command, masked, ref cursor);

        return bodies;
    }

    private static bool Listed(List<Placement> allowed, Placement stage, bool attached, bool denied)
    {
        if (stage.Body && attached)
            Folded(allowed, stage.Span.End.Value);
        else if (!stage.Body && !denied)
            allowed.Add(stage);

        return stage.Body ? attached : !denied;
    }

    private readonly record struct Placement(Range Span, bool Body, bool Opens);

    private static Placement[] Placed(Stage[] stages, string command)
    {
        var bodies = Embodied(stages, command);
        var placed = new Placement[stages.Length];
        var cursor = 0;

        for (var index = 0; index < stages.Length; index++)
        {
            var text = stages[index].Text;
            var found = command.IndexOf(text, cursor, StringComparison.Ordinal);
            var at = found < 0 ? cursor : found;

            cursor = Math.Min(command.Length, at + text.Length);
            placed[index] = new Placement(at..cursor, bodies[index], Heredoced(command, at, cursor));
        }

        return placed;
    }

    private static void Folded(List<Placement> allowed, int end)
    {
        var owner = allowed.FindLastIndex(entry => entry.Opens);
        var first = owner < 0 ? allowed.Count - 1 : owner;

        allowed[first] = allowed[first] with { Span = allowed[first].Span.Start..end };
        allowed.RemoveRange(first + 1, allowed.Count - first - 1);
    }

    private static bool Heredoced(string command, int start, int stop)
    {
        for (var at = command.IndexOf("<<", start, stop - start, StringComparison.Ordinal); at >= 0; at = command.IndexOf("<<", at + 2, stop - at - 2, StringComparison.Ordinal))
        {
            if (Opening(command, at) is not null)
                return true;
        }

        return false;
    }

    private static GuardVerdict Refusal(string segment, string? cwd, bool compound, string unfenceable) =>
        Unassigned(segment).Length > 0
            ? Refused(segment, cwd, compound, unfenceable) with { Routing = null, Replaces = null }
            : Refused(segment, cwd, compound, unfenceable);

    private static bool Untreed(string path)
    {
        if (!Path.IsPathFullyQualified(path) || Path.GetDirectoryName(path) is not { Length: > 0 } directory || !Directory.Exists(directory))
            return false;

        return Marker(directory) is null;
    }

    internal const string UnassignedMarker = "is not assigned in this command";

    internal static bool Unjudged(GuardVerdict verdict) => verdict.Reason?.Contains(UnassignedMarker, StringComparison.Ordinal) is true;

    private static string Unassigned(string segment) => Command(segment).Skip(1).FirstOrDefault(IsUnassigned) is { } variable
        ? string.Create(CultureInfo.InvariantCulture, $" '{variable}' {UnassignedMarker}, so where it points cannot be judged and it counts as inside the tree; pass the literal path, which is allowed when it resolves outside the tree.")
        : string.Empty;

    private static bool IsUnassigned(string operand)
    {
        if (operand.AsSpan().Trim('"') is not ['$', .. var rest] || Path.IsPathFullyQualified(Expanded(operand)))
            return false;

        var end = rest.IndexOfAny('/', '\\');
        var name = end < 0 ? rest : rest[..end];

        return IsName(name is ['{', .. var inner, '}'] ? inner : name);
    }

    private static ReadOnlySpan<char> Operands(string segment)
    {
        var text = segment.AsSpan().Trim();
        var gap = text.IndexOfAny(' ', '\t');

        return gap < 0 ? [] : text[gap..];
    }

    private static bool SubstitutionOnly(ReadOnlySpan<char> rest)
    {
        var found = false;

        for (rest = rest.TrimStart(); !rest.IsEmpty; rest = rest.TrimStart())
        {
            var flag = rest[0] is '-' or '>' or '<' || rest is [>= '0' and <= '9', '>', ..];
            var length = flag ? Word(rest) : Substitution(rest);

            if (length <= 0)
                return false;

            found |= !flag;
            rest = rest[length..];
        }

        return found;
    }

    private static int Word(ReadOnlySpan<char> text) => text.IndexOfAny(' ', '\t') is var gap and >= 0 ? gap : text.Length;

    private static int Substitution(ReadOnlySpan<char> rest)
    {
        var quoted = rest[0] is '"' ? 1 : 0;

        if (!rest[quoted..].StartsWith("$(", StringComparison.Ordinal) || Closing(rest, quoted + 1) is not (>= 0 and var close) || rest[(quoted + 2)..close].ContainsAny('/', '\\'))
            return -1;

        var end = close + 1 + quoted;

        return end <= rest.Length && (end == rest.Length || char.IsWhiteSpace(rest[end])) && (quoted is 0 || rest[end - 1] is '"') ? end : -1;
    }

    private static int Closing(ReadOnlySpan<char> text, int open)
    {
        var depth = 0;

        for (var index = open; index < text.Length; index++)
        {
            depth += text[index] switch { '(' => 1, ')' => -1, _ => 0 };

            if (depth is 0)
                return index;
        }

        return -1;
    }

    private static readonly Dictionary<string, string> NoValues = [with(StringComparer.Ordinal)];

    private static string? Environed(string command) =>
        Filled(command, NoValues, command) is var filled && !filled.Equals(command, StringComparison.Ordinal) ? filled : null;

    private static bool IsFindPattern(string program, string token) =>
        token is "-name" or "-iname" or "-path" or "-ipath" or "-wholename" or "-iwholename" or "-regex" or "-iregex" or "-lname" or "-ilname"
        && Path.GetFileNameWithoutExtension(program.AsSpan()) is "find";

    private static GuardVerdict? Looped(string command, string? cwd) =>
        Bound(command) && Iterating(command, cwd, Allowed) is { Denied: false } passes ? passes : null;

    private static bool Binds(string command, int at, int length) =>
        Bounded(command, at, length) ? !Inert(command.AsSpan(0, at)) && !Escaped(command.AsSpan(0, at)) : AttachedFlag.Binds(command.AsSpan(0, at), command.AsSpan(at + length));

    private static bool Sources(string command) =>
        Pipelines(command).Exists(pipeline => Tokenized(Unkeyworded(pipeline.Text)) is ["source" or "." or "eval", ..]);

    private static readonly SearchValues<char> Unstorable = SearchValues.Create("#\\(`<");
    private static readonly string[] Launchers = ["env", "exec", "nohup", "time", "timeout", "xargs", "command", "chmod", "sudo", "nice", "setsid", "stdbuf", "trap", "watch"];

    private static GuardVerdict Ruled(string command, string? cwd)
    {
        var replaced = Unrolling(command, cwd);

        return replaced.Denied || !Sleeping(command) ? replaced : Napping();
    }

    private static string? Unwritten(string command) =>
        Emptied(command) is var emptied && emptied.Length < command.Length && !Runs(emptied) ? emptied : null;

    private static string Emptied(string command)
    {
        var text = command;
        var quote = '\0';

        for (var index = 0; index < text.Length; index++)
        {
            quote = Quote(quote, text[index]);

            if (quote is '\0' && Opening(text, index) is { } heredoc)
                (text, index) = Stores(text, index, heredoc) ? (Removed(text, index, heredoc), index - 1) : (text, heredoc.Closed - 1);
        }

        return text;
    }

    private static string Removed(string text, int index, Heredoc heredoc) =>
        string.Concat(text.AsSpan(0, index), text.AsSpan(heredoc.Delimited, heredoc.Lined - heredoc.Delimited), text.AsSpan(heredoc.Closed));

    private static bool Stores(string command, int index, Heredoc heredoc)
    {
        var lined = command.LastIndexOf('\n', index) + 1;
        var line = string.Concat(command.AsSpan(lined, index - lined), command.AsSpan(heredoc.Delimited, heredoc.Lined - heredoc.Delimited));
        var opener = line[(line.AsSpan().LastIndexOfAny(';', '&') + 1)..].TrimStart();

        return opener.StartsWith("cat ", StringComparison.Ordinal) && !line.AsSpan().ContainsAny(Unstorable) && StdoutFile(opener) is not null;
    }

    private static bool Runs(string command) =>
        command.Contains('`')
            || command.Contains("$(", StringComparison.Ordinal)
            || command.Contains("()", StringComparison.Ordinal)
            || Defines(command)
        || Array.Exists(Detached(Stages(command)), static stage => Launches(stage.Text));

    private static bool Launches(string stage) => Command(Unkeyworded(stage)) switch
    {
        [var program, ..] when program.Contains('$') || program.AsSpan().ContainsAny(PathMarks) || Launchers.Contains(program, StringComparer.Ordinal) => true,
        _ => Shelled(stage),
    };

    private static bool Shelled(string text) =>
        Array.Exists(Tokens(text), static token => Bare(token) is var bare && (bare is "." || ShellHosts.Contains(Path.GetFileNameWithoutExtension(bare), StringComparer.OrdinalIgnoreCase)));

    private static GuardVerdict? Steadied(string command, string? cwd) =>
        Resolved(command, Bodiless(command)) is { } resolved && Compound(resolved, cwd) is { Denied: false } allowed ? allowed : null;

    private static ReadOnlySpan<char> Declared(ReadOnlySpan<char> statement)
    {
        var header = statement.IndexOf("() {", StringComparison.Ordinal);
        var body = header > 0 && IsName(statement[..header]) ? statement[(header + 4)..].TrimStart() : statement;
        var gap = body.IndexOf(' ');

        return gap > 0 && body[..gap] is "local" or "declare" or "export" or "readonly" ? body[(gap + 1)..].TrimStart() : statement;
    }

    private static bool Recordable(ReadOnlySpan<char> value) => value.IndexOfAny(UnplainPath) switch
    {
        < 0 => value.Length > 0,
        var at => value.LastIndexOfAny(UnplainPath) == at && Path.IsPathRooted(value) && value[at..] is ['$', >= '0' and <= '9', ..],
    };

    private static string? Exported(ReadOnlySpan<char> name) =>
        name is "HOME" ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : Environment.GetEnvironmentVariable(name.ToString());

    private static bool Escaped(ReadOnlySpan<char> before) =>
        before is [.., var lead, '\\'] && !char.IsWhiteSpace(lead) && lead is not (';' or '&' or '|' or '(' or '{' or '`' or '"' or '\'');

    private static bool Defines(string command) =>
        Pipelines(command).Exists(static pipeline => Array.Exists(Tokenized(pipeline.Text), static token => token is "function"));

    private static GuardVerdict Refused(string segment, string? cwd, bool compound, string unfenceable)
    {
        var trimmed = segment.Trim();

        if (WriteTarget(segment) is { Length: > 0 } written && TreeRelative(written, cwd) is var target)
            return new GuardVerdict(true, ShellWriteReason(trimmed, target) + Price(compound) + Nothing(compound, unfenceable), ShellWriteRouting(target), ShellWriter(target));

        var reason = Covered(trimmed) ? Reason("Bash", trimmed) : InTree(trimmed) + Unassigned(segment);

        return new GuardVerdict(true, reason + Price(compound) + Nothing(compound, unfenceable), BashRouting(trimmed), Replacement(TextKind(segment), trimmed));
    }

    private static string? CoveredOperand(string segment)
    {
        foreach (var token in Tokens(segment))
        {
            var bare = Bare(token);

            if (Covered(bare))
                return bare;
        }

        return null;
    }

    private static bool LongListing(string token) =>
        token is "--full-time" || token.StartsWith("--time-style", StringComparison.Ordinal) || ShortFlags(token, 'l');

    private static string Price(bool compound) => compound ? string.Empty : Priced;

    private static bool ShortFlags(string token, char flag) =>
        token is ['-', not '-', ..] && token.AsSpan(1).Contains(flag);
}

public readonly record struct GuardCoverage(string Detail, bool Complete);
