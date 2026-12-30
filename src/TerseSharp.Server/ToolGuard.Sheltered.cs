using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    internal const char QuotedLess = '\uE002';
    internal const char QuotedGreater = '\uE003';
    internal const char Clobber = '\uE004';
    internal const char BothStreams = '\uE005';

    private const char EscapedDoubleQuote = '\uE000';
    private const char EscapedSingleQuote = '\uE001';

    private static readonly SearchValues<char> Shelters = SearchValues.Create("\uE000\uE001\uE002\uE003\uE004\uE005");
    private static readonly SearchValues<string> Sheltering = SearchValues.Create(["\"", "'", ">|", ">&"], StringComparison.Ordinal);

    private static string Sheltered(string command)
    {
        if (!command.AsSpan().ContainsAny(Sheltering) || command.AsSpan().ContainsAny(Shelters))
            return command;

        var text = command.ToCharArray();
        var quote = '\0';

        for (var index = 0; index < text.Length; index++)
            (quote, index) = Shelter(text, command, quote, index);

        return quote is '\0' ? new string(text) : command;
    }

    private static (char Quote, int Index) Shelter(char[] text, string command, char quote, int index) => (quote, command[index]) switch
    {
        ('\0', '<') when Opening(command, index) is { } heredoc => (quote, heredoc.Closed - 1),
        (not '\'', '\\') => (quote, ShelterEscape(text, index + 1, quote)),
        ('\0', '>') when Attached(command.AsSpan(index + 1)) is not '\0' and var attached => (quote, ShelterAs(text, index + 1, attached)),
        (not '\0', '<') => (quote, ShelterAs(text, index, QuotedLess)),
        (not '\0', '>') => (quote, ShelterAs(text, index, QuotedGreater)),
        var (_, current) => (Quote(quote, current), index),
    };

    private static char Attached(ReadOnlySpan<char> rest) => rest switch
    {
        ['|', ..] => Clobber,
        ['&', .. var target] when target.TrimStart(' ') is [not ((>= '0' and <= '9') or '-'), ..] => BothStreams,
        _ => '\0',
    };

    private static int ShelterEscape(char[] text, int index, char quote) => (index < text.Length ? text[index] : '\0', quote) switch
    {
        ('"', _) => ShelterAs(text, index, EscapedDoubleQuote),
        ('\'', '\0') => ShelterAs(text, index, EscapedSingleQuote),
        _ => index,
    };

    private static int ShelterAs(char[] text, int index, char shelter)
    {
        text[index] = shelter;

        return index;
    }

    private static GuardVerdict Unsheltered(GuardVerdict verdict) => verdict with
    {
        Reason = Unsheltered(verdict.Reason) ?? string.Empty,
        Routing = Unsheltered(verdict.Routing),
        Replaces = Unsheltered(verdict.Replaces),
        Rewrite = Unsheltered(verdict.Rewrite),
        Allowance = Unsheltered(verdict.Allowance),
    };

    private static string? Unsheltered(string? text) => text is null || !text.AsSpan().ContainsAny(Shelters)
        ? text
        : text
            .Replace(EscapedDoubleQuote, '"')
            .Replace(EscapedSingleQuote, '\'')
            .Replace(QuotedLess, '<')
            .Replace(QuotedGreater, '>')
            .Replace(Clobber, '|')
            .Replace(BothStreams, '&');
}
