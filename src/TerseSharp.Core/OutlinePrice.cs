using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace TerseSharp.Core;

internal static class OutlinePrice
{
    private const int MaxFiles = 256;

    private static readonly ConcurrentDictionary<Priced, int> Known = new();

    public static int? Of(string path, string text)
    {
        var key = Priced.From(path, text);

        if (Known.TryGetValue(key, out var known))
            return known;

        var outline = OutlineService.FromText(path, text, signatures: true, ids: "short", usings: false);

        if (!outline.IsOk || outline.Value is not { } rendered)
            return null;

        var price = (rendered.Length + 3) / 4;

        if (Known.Count >= MaxFiles)
            Known.Clear();

        if (OfferMemo.Revision == key.Offers)
            Known[key] = price;

        return price;
    }

    private readonly record struct Priced(string Path, UInt128 High, UInt128 Low, int Offers)
    {
        public static Priced From(string path, string text)
        {
            Span<UInt128> hash = stackalloc UInt128[2];

            SHA256.HashData(MemoryMarshal.AsBytes(text.AsSpan()), MemoryMarshal.AsBytes(hash));

            return new(path, hash[0], hash[1], OfferMemo.Revision);
        }
    }
}
