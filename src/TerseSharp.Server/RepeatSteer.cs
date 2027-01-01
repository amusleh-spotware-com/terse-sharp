using System.Collections.Frozen;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TerseSharp.Server;

public static class RepeatSteer
{
    public const int Threshold = 2;

    public static readonly FrozenDictionary<string, string> Plural = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["read_text"] = "paths",
        ["get_file_outline"] = "paths",
        ["diff_text"] = "paths",
        ["changed_files"] = "paths",
        ["get_symbol"] = "symbolIds",
        ["get_symbol_source"] = "symbolIds",
        ["replace_symbol"] = "symbolIds",
        ["add_member"] = "declarations",
        ["search_symbols"] = "queries",
        ["search_text"] = "queries",
        ["search_regex"] = "queries",
        ["run_tests"] = "projects",
        ["find_files"] = "globs",
        ["get_type_outline"] = "symbolIds",
        ["write_text"] = "files",
        ["edit_text"] = "edits",
        ["resx_set"] = "files",
        ["analyze"] = "paths",
        ["format"] = "paths",
        ["cleanup"] = "paths",
        ["gate"] = "paths",
        ["delete_symbol"] = "symbolIds",
        ["workspace_status"] = "guards",
        ["build"] = "projects",
        ["list_tests"] = "projects",
        ["diff_symbols"] = "paths",
        ["find_usages"] = "symbolIds",
        ["xaml_validate"] = "paths",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly Lock Gate = new();

    private static string last = string.Empty;
    private static int run;

    public static McpRequestFilter<CallToolRequestParams, CallToolResult> Filter() => next => async (request, cancellationToken) =>
    {
        var result = await next(request, cancellationToken).ConfigureAwait(false);

        if (request.Params is not { Name.Length: > 0 } parameters)
            return result;

        var answered = result.Content is [TextContentBlock { Text: var answer }, ..] ? answer : string.Empty;

        if (IdenticalCall.Note(parameters.Name, parameters, result) is { } repeat)
            TrailingNote.Append(result, repeat);

        if (Steer(parameters.Name, Batched(parameters, parameters.Name), Unbatchable(parameters, parameters.Name), Argument(parameters, parameters.Name), Mode(parameters)) is { } note)
            TrailingNote.Append(result, note);

        Answered(answered);

        return result;
    };

    private static readonly FrozenDictionary<string, string[]> PerEntryOnly = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["read_text"] = ["startLine", "endLine", "lines", "ranges", "tail", "section", "occurrence", "select", "ref"],
        ["write_text"] = ["delete", "recursive", "ref"],
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static bool Unbatchable(CallToolRequestParams parameters, string tool) =>
        parameters.Arguments is { } arguments
        && (Carries(arguments, Replay) || Carries(arguments, PerEntryOnly.GetValueOrDefault(tool, [])) || MovesWhole(arguments, tool));

    private static bool Carries(IDictionary<string, JsonElement> arguments, string[] names)
    {
        foreach (var name in names)
        {
            if (arguments.TryGetValue(name, out var value) && value.ValueKind is not (JsonValueKind.False or JsonValueKind.Null))
                return true;
        }

        return false;
    }

    internal static bool Batched(CallToolRequestParams parameters, string tool) =>
        parameters.Arguments is { } arguments && (CarriesPlural(arguments, tool) || BatchesTests(arguments, tool));

    public static string? Steer(string tool, bool batched = false, bool unbatchable = false, string? value = null, string mode = "")
    {
        if (unbatchable || batched)
        {
            Reset();

            return null;
        }

        if (Dependent(value))
            Reset();

        var (count, seen, captured) = Counted(tool, value, mode);

        return Repeated(tool, count, seen, captured, mode);
    }

    private static string? Repeated(string tool, int count, string[] seen, int captured, string mode)
    {
        if (count != Threshold || PluralOf(tool, mode) is not { } plural || (captured != count && SingularOnly.AsSpan().Contains(tool)))
            return null;

        if (RowMove(tool, mode))
            return string.Create(CultureInfo.InvariantCulture, $"{count} {tool} calls in a row - pass rows=[...] with the next {Math.Min(count, MaxBatch)}+ in ONE call: {RowShape}");

        if (Shape.TryGetValue(tool, out var shape))
            return string.Create(CultureInfo.InvariantCulture, $"{count} {tool} calls in a row - pass {plural}=[...] with the next {Math.Min(count, MaxBatch)}+ in ONE call: {shape}");

        return Concrete(seen, count, captured) is { } filled
            ? string.Create(CultureInfo.InvariantCulture, $"{count} {tool} calls in a row - these are ONE call: {plural}=[{filled}]")
            : string.Create(CultureInfo.InvariantCulture, $"{count} {tool} calls in a row - pass {plural}=[...] with the next {Math.Min(count, MaxBatch)}+ in ONE call");
    }

    private const int MaxBatch = 10;
    private static readonly string[] SingularOnly = ["workspace_status"];

    public static void Forget() => Reset();

    public static void Answered(string answer)
    {
        lock (Gate)
            previous = answer;
    }

    private static (int Count, string[] Seen, int Captured) Counted(string tool, string? value, string mode)
    {
        lock (Gate)
        {
            if (!string.Equals(last, tool, StringComparison.Ordinal) || !string.Equals(lastMode, mode, StringComparison.Ordinal))
            {
                run = 0;
                captured = 0;
                Values.Clear();
            }

            run++;
            last = tool;
            lastMode = mode;

            if (value is { Length: > 0 })
            {
                captured++;

                if (Values.Count < MaxBatch && !Values.Contains(value, StringComparer.Ordinal))
                    Values.Add(value);
            }

            return (run, [.. Values], captured);
        }
    }

    private const int MaxValueLength = 80;
    private static readonly List<string> Values = [with(MaxBatch)];
    public static readonly FrozenDictionary<string, string> Singular = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["read_text"] = "path",
        ["get_file_outline"] = "path",
        ["diff_text"] = "path",
        ["changed_files"] = "path",
        ["get_symbol"] = "symbolId",
        ["get_symbol_source"] = "symbolId",
        ["replace_symbol"] = "symbolId",
        ["search_text"] = "query",
        ["search_regex"] = "query",
        ["run_tests"] = "project",
        ["find_files"] = "glob",
        ["get_type_outline"] = "symbolId",
        ["analyze"] = "path",
        ["format"] = "path",
        ["workspace_status"] = "guard",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static string? Argument(CallToolRequestParams parameters, string tool)
    {
        if (!Singular.TryGetValue(tool, out var name) || parameters.Arguments is not { } arguments)
            return null;

        if (RunsTests(tool, arguments))
            name = "test";

        if (!arguments.TryGetValue(name, out var element)
            && !(string.Equals(name, "symbolId", StringComparison.Ordinal) && arguments.TryGetValue("symbol", out element)))
        {
            return null;
        }

        return element.ValueKind is JsonValueKind.String ? element.GetString() : null;
    }

    private static string? Concrete(string[] seen, int count, int captured)
    {
        if (captured != count || seen.Length < Threshold)
            return null;

        var builder = new StringBuilder();

        foreach (var value in seen)
        {
            if (value.Length > MaxValueLength || builder.Length > MaxSteerLength)
                return null;

            if (builder.Length > 0)
                builder.Append(", ");

            builder.Append('"').Append(value.Replace("\"", "\\\"", StringComparison.Ordinal)).Append('"');
        }

        return builder.ToString();
    }

    private const int MaxSteerLength = 120;
    private static int captured;
    private static readonly FrozenDictionary<string, string> Shape = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["edit_text"] = "each entry is {path, oldText, newText} and may carry its OWN path, so a run across DIFFERENT files is one call",
        ["write_text"] = "each entry is {path, content} and carries its OWN path, and every .cs among them shares ONE compile gate",
        ["resx_set"] = "each entry is {path, entries} and carries its OWN path, so one key across many culture files is ONE call - comment= is written into every file of the batch, and the cap is 10 files per call, so 46 cultures is 5 calls, not 46",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static void Reset()
    {
        lock (Gate)
        {
            last = string.Empty;
            lastMode = string.Empty;
            run = 0;
            captured = 0;
            previous = string.Empty;
            Values.Clear();
        }
    }

    private static string previous = string.Empty;

    private static bool Dependent(string? value)
    {
        lock (Gate)
        {
            return previous.StartsWith("ERROR", StringComparison.Ordinal)
                || previous.AsSpan(0, Math.Min(previous.Length, VerdictSpan)).Contains("timed out", StringComparison.OrdinalIgnoreCase)
                || Named(previous, value);
        }
    }

    private static bool Named(string answer, string? value)
    {
        if (value is not { Length: >= MinNamedLength })
            return false;

        var leaf = Leaf(value);

        return answer.Contains(value, StringComparison.Ordinal)
            || (leaf.Length >= MinNamedLength && answer.AsSpan().Contains(leaf, StringComparison.Ordinal));
    }

    private static ReadOnlySpan<char> Leaf(string value)
    {
        var name = value.AsSpan();
        var open = name.IndexOf('(');

        if (open >= 0)
            name = name[..open];

        var separator = name.LastIndexOfAny('/', '\\');

        return separator >= 0 ? name[(separator + 1)..] : name[(name.LastIndexOf('.') + 1)..];
    }

    private const int MinNamedLength = 4;
    private const int VerdictSpan = 400;
    private static string lastMode = string.Empty;
    private static readonly string[] CallWide = ["dryRun", "workspace", "allowErrors", "verbose", "staged", "baseRef", "ref", "root", "untracked", "exclude", "scope", "kind"];
    private static readonly string[] FileSet = ["glob", "path", "paths"];

    public static string Mode(CallToolRequestParams parameters)
    {
        if (parameters.Arguments is not { } arguments)
            return string.Empty;

        var mode = RunsTests(parameters.Name, arguments) ? new StringBuilder(TestsMode).Append(Project(arguments)).Append(';') : null;

        foreach (var name in Carries(arguments, ToPath) ? MoveWide : Shared(parameters.Name))
        {
            if (arguments.TryGetValue(name, out var value) && value.ValueKind is not (JsonValueKind.False or JsonValueKind.Null))
                (mode ??= new StringBuilder()).Append(name).Append('=').Append(value.GetRawText()).Append(';');
        }

        return mode?.ToString() ?? string.Empty;
    }

    private static string[] Shared(string tool) => tool is "search_text" or "search_regex" or "search_symbols" ? [.. CallWide, .. FileSet] : CallWide;

    private static bool MovesWhole(IDictionary<string, JsonElement> arguments, string tool) =>
        MovedWhole.TryGetValue(tool, out var moved) && Carries(arguments, ToPath) && Carries(arguments, moved);

    private static readonly FrozenDictionary<string, string[]> MovedWhole = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["edit_text"] = ["section", "rows"],
    }.ToFrozenDictionary(StringComparer.Ordinal);
    private static readonly string[] ToPath = ["toPath"];
    private static readonly string[] Replay = ["retryWith"];
    private static readonly string[] MoveWide = ["toPath", "path", "dryRun", "workspace", "allowErrors", "verbose"];
    private const string RowShape = "each entry is {row, newText} with newText optional, every row moving from the ONE path= into the ONE toPath=, at most 25 per call";

    private static bool RowMove(string tool, string mode) =>
        tool is "edit_text" && mode.StartsWith("toPath=", StringComparison.Ordinal);

    private const string TestsMode = "tests:project=";

    private static bool RunsTests(string tool, IDictionary<string, JsonElement> arguments) =>
        tool is "run_tests" && arguments.TryGetValue("test", out var test) && test.ValueKind is JsonValueKind.String;

    private static string Project(IDictionary<string, JsonElement> arguments) =>
        arguments.TryGetValue("project", out var project) ? project.GetRawText() : string.Empty;

    private static string? PluralOf(string tool, string mode) =>
        tool is "run_tests" && mode.StartsWith(TestsMode, StringComparison.Ordinal) ? "tests" : Plural.GetValueOrDefault(tool);

    private static bool CarriesPlural(IDictionary<string, JsonElement> arguments, string tool) =>
        Plural.TryGetValue(tool, out var plural) && arguments.ContainsKey(plural);

    private static bool BatchesTests(IDictionary<string, JsonElement> arguments, string tool) =>
        tool is "run_tests" && arguments.ContainsKey("tests");
}
