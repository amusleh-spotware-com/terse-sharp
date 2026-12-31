using System.Collections.Concurrent;

namespace TerseSharp.Core;

public static class OfferMemo
{
    private static readonly ConcurrentDictionary<(string Tool, string Offer), byte> Shown = new();

    private static volatile bool remembers;

    public static void Remember(bool once) => remembers = once;

    private static readonly System.Runtime.CompilerServices.StrongBox<int> Changes = new();

    internal static int Revision => Volatile.Read(ref Changes.Value);

    public static bool First(string tool, string offer) => !remembers || (Shown.TryAdd((tool, offer), 0) && IsNoted());

    private static bool IsNoted()
    {
        Interlocked.Increment(ref Changes.Value);

        return true;
    }

    public static bool IsShown(string tool, string offer) => Shown.ContainsKey((tool, offer));

    private static readonly Dictionary<string, string> Latest = [with(StringComparer.OrdinalIgnoreCase)];

    private static readonly Lock Telling = new();

    public static bool Changed(string topic, string value)
    {
        if (!remembers)
            return true;

        lock (Telling)
        {
            if (Latest.TryGetValue(topic, out var last) && last.Equals(value, StringComparison.Ordinal))
                return false;

            Latest[topic] = value;

            return true;
        }
    }

    public static void Forget()
    {
        Shown.Clear();
        Interlocked.Increment(ref Changes.Value);

        lock (Telling)
            Latest.Clear();
    }
}
