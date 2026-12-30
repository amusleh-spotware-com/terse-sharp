using System.Buffers;
using System.Text;

namespace TerseSharp.Server;

internal static class ShellWord
{
    private static readonly SearchValues<char> Terminators = SearchValues.Create(" \t\r\n;|&<>()");
    private static readonly SearchValues<char> Dynamic = SearchValues.Create("$`*?[]{}");
    private static readonly SearchValues<char> NameParts = SearchValues.Create("/\\.");

    public static string Read(string text, int start)
    {
        var value = new StringBuilder();
        var quote = '\0';

        for (var index = start; index < text.Length && (quote is not '\0' || !Terminators.Contains(text[index])); index++)
        {
            var current = text[index];

            if (current is '\\' && quote is not '\'')
                value.Append(Escaped(text.AsSpan(++index)));
            else if (Toggled(quote, current) is var next && next == quote)
                value.Append(current);
            else
                quote = next;
        }

        return value.ToString();
    }

    public static bool IsReadable(ReadOnlySpan<char> word)
    {
        var last = word.LastIndexOfAny(Dynamic);

        return last < 0 ? !word.IsEmpty : word[(last + 1)..].ContainsAny(NameParts);
    }

    public static char Toggled(char quote, char current) => (quote, current) switch
    {
        ('\0', '"' or '\'') => current,
        _ when quote == current => '\0',
        _ => quote,
    };

    private static string Escaped(ReadOnlySpan<char> rest) => rest switch
    {
        [] => "\\",
        [var next, ..] when char.IsAsciiLetterOrDigit(next) || next is '.' or '_' => "\\" + next,
        [var next, ..] => next.ToString(),
    };
}
