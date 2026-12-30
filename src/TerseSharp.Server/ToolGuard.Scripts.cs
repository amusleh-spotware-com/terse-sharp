using System.Buffers;
using System.Text.RegularExpressions;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string Unread = "w";

    private static readonly SearchValues<string> AwkCalls = SearchValues.Create(["system", "getline", "@load", "@include"], StringComparison.Ordinal);

    private static bool PrintsWithAwk(string segment, string[] command)
    {
        if (segment.AsSpan().ContainsAny(AwkCalls) || Array.Exists(command, LoadsAwk))
            return false;

        var code = AwkCode(segment).AsSpan();
        var print = code.IndexOf("print", StringComparison.Ordinal);

        return print < 0 || !code[print..].ContainsAny(QuotedGreater, '|');
    }

    private static string AwkCode(string segment)
    {
        var parts = segment.Split('\'');

        if (parts is not [var before, var program, var after] || program.AsSpan().ContainsAny("/#>") || (before + after).Contains('"'))
            return segment;

        var code = AwkText().Replace(program, " ");

        return code.Contains('"') ? segment : code;
    }

    [GeneratedRegex("""
        "(?:\\.|[^"\\])*"
        """)]
    private static partial Regex AwkText();

    private static bool LoadsAwk(string token) => token is ['-', 'f' or 'i' or 'E' or 'l', ..] or ['-', '-', _, ..];

    private static bool PrintsWithSed(string[] command) =>
        SedScripts(command) is { Count: > 0 } scripts && scripts.TrueForAll(static script => PrintingScript().IsMatch(script.Trim()));

    private static List<string> SedScripts(string[] command)
    {
        List<string> scripts = [];
        var operand = string.Empty;

        for (var index = 1; index < command.Length; index++)
        {
            var read = SedScript(command, index);

            scripts.AddRange(read is null ? [] : [read]);
            operand = operand.Length is 0 && !command[index].StartsWith('-') ? command[index] : operand;
            index += TakesScript(command[index]) ? 1 : 0;
        }

        return scripts is [] ? [operand] : scripts;
    }

    private static string? SedScript(string[] command, int index) => command[index] switch
    {
        var token when TakesScript(token) => index + 1 < command.Length ? command[index + 1] : Unread,
        ['-', '-', 'e', 'x', 'p', 'r', 'e', 's', 's', 'i', 'o', 'n', '=', .. var script] => script,
        ['-', '-', 'f', ..] or ['-', 'f', ..] or ['-', not ('-' or 'i'), .., 'f'] => Unread,
        ['-', 'e', .. var script] => script,
        _ => null,
    };

    private static bool EditsInPlace(string token)
    {
        if (token is not ['-', not '-', ..])
            return token.StartsWith("--in-place", StringComparison.Ordinal);

        var stop = token.AsSpan().IndexOfAny("efl");

        return token.AsSpan(0, stop < 0 ? token.Length : stop).Contains('i');
    }
}
