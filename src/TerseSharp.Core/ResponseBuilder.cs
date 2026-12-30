using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TerseSharp.Core;

public sealed class ResponseBuilder(string tool, string argument)
{
    private const int SteerThreshold = 25;

    private readonly List<Entry> entries = [with(16)];
    private bool verbose;

    public ResponseBuilder Verbose(bool value)
    {
        verbose = value;

        return this;
    }

    public ResponseBuilder Summary(int shown, int total, string unit) => Summary(shown, total, unit, null);

    public ResponseBuilder Summary(int shown, int total, string unit, string? narrowWith)
    {
        entries.Add(new Entry(EntryKind.Summary, string.Empty, new Counted(shown, total, unit, narrowWith)));

        return this;
    }

    public ResponseBuilder Note(string note) => Append(EntryKind.Note, note);

    public ResponseBuilder Line(string line) => Append(EntryKind.Record, line);

    public override string ToString() => verbose ? Verbatim() : Compressed();

    private ResponseBuilder Append(EntryKind kind, string text)
    {
        entries.Add(new Entry(kind, text, default));

        return this;
    }

    private string Verbatim()
    {
        var text = new StringBuilder(512);

        text.Append(tool);

        if (!string.IsNullOrEmpty(argument))
            text.Append(' ').Append(argument);

        text.Append('\n');

        foreach (var entry in entries)
            text.Append(Rendered(entry, verbatim: true)).Append('\n');

        return text.ToString().TrimEnd('\n');
    }

    private string Compressed()
    {
        var text = new StringBuilder(512);

        foreach (var entry in entries)
        {
            if (entry.Offer is { } offer && !OfferMemo.First(tool, offer))
                continue;

            text.Append(Rendered(entry, verbatim: false)).Append('\n');
        }

        while (text is [.., '\n'])
            text.Length--;

        return text.ToString();
    }

    private string Full(Counted count)
    {
        var truncated = count.Total > count.Shown;

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{count.Shown} {count.Unit} (truncated={(truncated ? "true" : "false")}, total={count.Total}){(truncated ? Steer(count) : Advertised(count))}\n");
    }

    private string Brief(Counted count) => count.Total > count.Shown
        ? string.Create(CultureInfo.InvariantCulture, $"{count.Shown}/{count.Total} {count.Unit} truncated - {count.Total - count.Shown} NOT shown{Ceiling(count)}{Steer(count)}")
        : string.Create(CultureInfo.InvariantCulture, $"{count.Shown} {count.Unit}{Offered(count)}");

    private string Advertised(Counted count) =>
        count.Shown >= SteerThreshold ? Steer(count) : string.Empty;

    private static string Ceiling(Counted count) => count.Shown is ResultCap.Ceiling
        ? string.Create(CultureInfo.InvariantCulture, $" - one answer holds at most {ResultCap.Ceiling}")
        : string.Empty;

    private string Steer(Counted count) => count.NarrowWith is { Length: > 0 } narrow && Trimmed(narrow, count.Shown) is { Length: > 0 } kept
        ? " - narrow with " + Filled(kept, count.Total)
        : string.Empty;

    private enum EntryKind
    {
        Summary,
        Note,
        Record,
        Answered
    }

    private readonly record struct Counted(int Shown, int Total, string Unit, string? NarrowWith);

    private readonly record struct Entry(EntryKind Kind, string Text, Counted Count, string? Offer = null);

    private bool chosen;

    public ResponseBuilder Chosen(bool byCaller)
    {
        chosen = byCaller;

        return this;
    }

    private string Trimmed(string narrow, int shown)
    {
        if (!chosen && shown < ResultCap.Ceiling)
            return narrow;

        var kept = new List<string>(4);

        foreach (var part in narrow.Split(" or ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!part.Contains("maxResults", StringComparison.Ordinal))
                kept.Add(part.TrimEnd(','));
        }

        return string.Join(" or ", kept);
    }

    private string Filled(string narrow, int total) => chosen || total <= 0 || !narrow.EndsWith("maxResults=", StringComparison.Ordinal)
        ? narrow
        : string.Create(CultureInfo.InvariantCulture, $"{narrow}{Math.Min(total, ResultCap.Ceiling)}");

    public ResponseBuilder Answered(int answered, int requested, string unit)
    {
        entries.Insert(0, new Entry(EntryKind.Answered, string.Empty, new Counted(answered, requested, unit, null)));

        return this;
    }

    private string Rendered(Entry entry, bool verbatim) => entry.Kind switch
    {
        EntryKind.Summary => verbatim ? Full(entry.Count) : Brief(entry.Count),
        EntryKind.Answered => verbatim ? Restored(entry.Count) : Resolved(entry.Count),
        _ => entry.Text,
    };

    private static string Resolved(Counted count) => count.Total > count.Shown
        ? string.Create(CultureInfo.InvariantCulture, $"{count.Shown}/{count.Total} {count.Unit}")
        : string.Create(CultureInfo.InvariantCulture, $"{count.Shown} {count.Unit}");

    private static string Restored(Counted count) => count.Total > count.Shown
        ? string.Create(CultureInfo.InvariantCulture, $"{count.Shown}/{count.Total} {count.Unit} (resolved={count.Shown}, total={count.Total})\n")
        : string.Create(CultureInfo.InvariantCulture, $"{count.Shown} {count.Unit} (truncated=false, total={count.Total})\n");

    public ResponseBuilder Offer(string offer, string note)
    {
        entries.Add(new Entry(EntryKind.Note, note, default, offer));

        return this;
    }

    private string Offered(Counted count) =>
        Advertised(count) is { Length: > 0 } steer && OfferMemo.First(tool, "listing") ? steer : string.Empty;

    public static string Quoted(string value) => "\"" + JsonEncodedText.Encode(value, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).Value + "\"";

    public static string Next(string tool, string parameter, IReadOnlyList<string> entries)
    {
        var next = new StringBuilder("next: ").Append(tool).Append(' ').Append(parameter).Append("=[");

        for (var index = 0; index < entries.Count; index++)
            next.Append(index is 0 ? string.Empty : ", ").Append(Quoted(entries[index]));

        return next.Append(']').ToString();
    }
}
