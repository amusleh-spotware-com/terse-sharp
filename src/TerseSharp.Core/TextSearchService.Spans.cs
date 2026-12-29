using System.Text;

namespace TerseSharp.Core;

public static partial class TextSearchService
{
    private const int MaxJoinedCharacters = 2000;

    private const string SpanSeparator = " | ";

    private static List<TextMatch> EveryMatch(ReadOnlySpan<char> text, Range reach, TextMatcher matcher)
    {
        if (matcher.Expressions.Length is 1)
            return Gathered(text, reach, matcher, 0);

        List<TextMatch> found = [];

        for (var query = 0; query < matcher.Expressions.Length; query++)
            found.AddRange(Gathered(text, reach, matcher, query));

        return found;
    }

    private static List<TextMatch> Gathered(ReadOnlySpan<char> text, Range reach, TextMatcher matcher, int query)
    {
        List<TextMatch> found = [];

        foreach (var match in matcher.Expressions[query].EnumerateMatches(text, reach.Start.Value))
        {
            if (match.Index >= reach.End.Value)
                break;

            var span = text.Slice(match.Index, match.Length);
            var lead = span.IndexOfAnyExceptWhiteSpace();

            if (lead >= 0)
                found.Add(new TextMatch(match.Index + lead, span[lead..].TrimEnd().Length, query));
        }

        return found;
    }

    private static string Joined(ReadOnlySpan<char> text, List<TextMatch> spans)
    {
        var joined = new StringBuilder(64);
        var printed = 0;

        while (printed < spans.Count && joined.Length < MaxJoinedCharacters)
        {
            var span = text.Slice(spans[printed].At, spans[printed].Length);

            joined.Append(printed is 0 ? string.Empty : SpanSeparator);
            joined = span.Length <= MaxLineLength ? joined.Append(span) : joined.Append(Shorten(span));
            printed++;
        }

        if (printed < spans.Count)
            joined.Append(CultureInfo.InvariantCulture, $"{RecordSeparator}+{spans.Count - printed} more on this line");

        return joined.ToString();
    }

    private static List<string> Flattened(List<LineHit> shown, TextSearchRequest request)
    {
        List<string> records = [.. shown.SelectMany(hit => hit.Records)];

        return request.Unique ? Collapsed(records) : records;
    }

    private static List<string> Bounded(List<string> records, TextSearchRequest request) => request.Unique
        ? records[..ResultCap.Shown(records.Count, request.MaxResults)]
        : records;

    private static string? CountNote(int records, TextSearchRequest request, SearchTally tally) => (request.Unique && records < Math.Max(tally.Matches, tally.Shown), tally.Matches > tally.Shown) switch
    {
        (true, true) => string.Create(CultureInfo.InvariantCulture, $"unique: {records} distinct match(es) collapsed from the {tally.Matches} on the {tally.Shown} line(s) shown; the x<count> on a record counts matches"),
        (true, false) => string.Create(CultureInfo.InvariantCulture, $"unique: {records} distinct line(s) collapsed from the {tally.Shown} shown; the x<count> on a record counts only what was shown"),
        (false, true) => string.Create(CultureInfo.InvariantCulture, $"{tally.Matches} matches on the {tally.Shown} line(s) shown - the count above is matching lines"),
        _ => null,
    };

    private readonly record struct LineHit(string[] Records, int Matches)
    {
        public static LineHit Single(string record) => new([record], 1);
    }

    private readonly record struct LineRecord(string Position, string Queries, string Declaration, string Around)
    {
        public LineHit Whole(ReadOnlySpan<char> line) => LineHit.Single(Rendered(Queries, Shorten(line)));

        public LineHit Spanned(ReadOnlySpan<char> text, List<TextMatch> spans, bool unique) => unique
            ? new(Separate(text, spans), spans.Count)
            : new([Rendered(Queries, Joined(text, spans))], spans.Count);

        private string[] Separate(ReadOnlySpan<char> text, List<TextMatch> spans)
        {
            var records = new string[spans.Count];

            for (var index = 0; index < records.Length; index++)
            {
                var span = spans[index];

                records[index] = Rendered(Queries.Length is 0 ? string.Empty : Tag(span.Query) + " ", Shorten(text.Slice(span.At, span.Length)));
            }

            return records;
        }

        private string Rendered(string queries, string payload) => string.Concat([Position, queries, Declaration, payload, Around]);
    }
}
