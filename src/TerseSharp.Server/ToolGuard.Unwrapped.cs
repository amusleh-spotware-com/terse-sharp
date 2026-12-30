using System.Buffers;
using System.Text.RegularExpressions;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string EscapedInQuotes = "\\\uE000";

    private static readonly SearchValues<char> ComputedInQuotes = SearchValues.Create("$`\\");
    private static readonly string[] ScriptShells = ["bash", "sh", "zsh", "dash", "ksh"];
    private static readonly string[] BuiltinPrefixes = ["command ", "builtin "];

    private static Core? Unwrapped(string segment)
    {
        var words = Words(Unkeyworded(segment.Trim()));
        var start = Array.FindIndex(words, static word => Bare(word) is { Length: > 0 } bare && !IsAssignment(bare));

        if (start < 0)
            return null;

        var rest = new ReadOnlySpan<string>(words, start + 1, words.Length - start - 1);

        return Driver(Bare(words[start])) switch
        {
            "env" => Fully(Enveloped(rest)),
            "command" or "builtin" when rest is [not ['-', ..], ..] => Fully(string.Join(' ', rest)),
            var shell when ScriptShells.Contains(shell, StringComparer.OrdinalIgnoreCase) => Fully(Script(rest)),
            var loop when loop.Equals("foreach-object", StringComparison.OrdinalIgnoreCase) || loop is "%" => Firmly(Block(segment)),
            var launcher => Firmly(Launched(launcher, rest)),
        };
    }

    private static string? Script(ReadOnlySpan<string> words)
    {
        for (var index = 0; index + 1 < words.Length && words[index] is ['-' or '+', ..]; index++)
        {
            if (ShortFlags(words[index], 'c'))
                return Quotation(words[index + 1]);

            if (words[index] is [_, not '-', ..] and [.., 'o' or 'O'])
                index++;
        }

        return null;
    }

    private static string? Quotation(string word) => word switch
    {
        ['\'', .. var rest] when Enquoted(rest, '\'') is { } script && !PositionalReference().IsMatch(script) => Unsheltered(script),
        ['"', .. var rest] when Enquoted(rest, '"')?.Replace(EscapedInQuotes, "\"", StringComparison.Ordinal) is { } script && !script.AsSpan().ContainsAny(ComputedInQuotes) => Unsheltered(script),
        _ => null,
    };

    private static string? Enquoted(string rest, char quote)
    {
        var close = rest.IndexOf(quote);

        return close > 0 && rest.AsSpan(close + 1).Trim(")};").IsEmpty ? rest[..close] : null;
    }

    private static ReadOnlySpan<char> Unprefixed(ReadOnlySpan<char> statement)
    {
        var rest = statement;

        while (Prefix(rest) is > 0 and var width)
            rest = rest[width..].TrimStart();

        return rest;
    }

    private static int Prefix(ReadOnlySpan<char> statement)
    {
        foreach (var prefix in BuiltinPrefixes)
        {
            if (statement.StartsWith(prefix, StringComparison.Ordinal))
                return prefix.Length;
        }

        return 0;
    }

    [GeneratedRegex(@"\$\{?[\d@*#]")]
    private static partial Regex PositionalReference();
}
