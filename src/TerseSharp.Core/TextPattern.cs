using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace TerseSharp.Core;

internal static class TextPattern
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);

    private static readonly ConcurrentDictionary<string, Regex> Built = new(StringComparer.Ordinal);

    public static Regex For(string expression) => Built.GetOrAdd(expression, static asked => new Regex(asked, RegexOptions.CultureInvariant | RegexOptions.Multiline | RegexOptions.AnyNewLine, Limit));

    public static bool IsReadable(string expression)
    {
        try
        {
            return expression.Length > 0 && !For(expression).IsMatch(string.Empty);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
