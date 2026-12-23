using System.Buffers;
using System.Text.Json.Nodes;

namespace TerseSharp.Server;

internal static class ShellRun
{
    internal const int MaxStored = 4000;

    private const int MinDerivedLength = 6;

    private static readonly HashSet<string> ReadCommands =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "cat", "head", "tail", "grep", "rg", "find", "fd", "ls", "dir", "tree", "wc", "echo", "printf", "pwd", "date",
        "whoami", "type", "which", "where", "file", "stat", "du", "df", "hostname", "uname",
    ];

    private static readonly HashSet<string> GitReads =
    [
        with(StringComparer.Ordinal),
        "status", "log", "show", "diff", "branch", "rev-parse", "ls-files", "remote", "describe", "blame", "shortlog",
    ];

    private static readonly SearchValues<char> Separators = SearchValues.Create(" \t\r\n\"'=:,;|&()<>");

    internal static RunCall? Called(JsonObject? input, JsonNode? response) =>
        input?["command"] is JsonValue value && value.TryGetValue(out string? command) && IsReadOnly(command)
            ? new RunCall(BatchRun.ShellTool, Bounded(command), string.Empty, 1, Bounded(Answer(response)))
            : null;

    internal static bool IsReadOnly(string command)
    {
        var words = command.AsSpan().Trim();
        var end = words.IndexOfAnyWhiteSpace();
        var first = Path.GetFileNameWithoutExtension(end < 0 ? words : words[..end]);

        return first.Equals("git", StringComparison.OrdinalIgnoreCase)
            ? end >= 0 && GitReads.GetAlternateLookup<ReadOnlySpan<char>>().Contains(FirstWord(words[end..]))
            : ReadCommands.GetAlternateLookup<ReadOnlySpan<char>>().Contains(first);
    }

    internal static bool Follows(RunCall before, RunCall now)
    {
        var command = now.Value.AsSpan();

        while (command.Length > 0)
        {
            var end = command.IndexOfAny(Separators);
            var token = end < 0 ? command : command[..end];

            if (Derived(token, before))
                return true;

            command = end < 0 ? [] : command[(end + 1)..];
        }

        return false;
    }

    private static bool Derived(ReadOnlySpan<char> token, RunCall before) =>
        token.Length >= MinDerivedLength && before.Answer.AsSpan().Contains(token, StringComparison.Ordinal) && !before.Value.AsSpan().Contains(token, StringComparison.Ordinal);

    private static ReadOnlySpan<char> FirstWord(ReadOnlySpan<char> text)
    {
        var trimmed = text.TrimStart();
        var end = trimmed.IndexOfAnyWhiteSpace();

        return end < 0 ? trimmed : trimmed[..end];
    }

    internal static string Answer(JsonNode? response) => response switch
    {
        null => string.Empty,
        JsonValue value when value.TryGetValue(out string? text) => text,
        JsonObject members when members["stdout"] is JsonValue stdout && stdout.TryGetValue(out string? output) => output,
        _ => response.ToJsonString(),
    };

    internal static string Bounded(string text) => text.Length <= MaxStored ? text : text[..MaxStored];
}
