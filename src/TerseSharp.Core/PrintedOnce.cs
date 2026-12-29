using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal static class PrintedOnce
{
    private const string Topic = "printed-once";

    private static readonly ConcurrentDictionary<string, string> KeyByText = new(StringComparer.Ordinal);

    public static bool IsDue(string key, string text)
    {
        KeyByText[text] = key;

        return !OfferMemo.IsShown(Topic, key);
    }

    public static string Told(string text)
    {
        if (KeyByText.TryGetValue(text, out var key))
            _ = OfferMemo.First(Topic, key);

        return text;
    }
}
