using System.Text;
using System.Text.RegularExpressions;

namespace TerseSharp.Core;

internal sealed class ResxLookup
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    private readonly string key;
    private readonly string quoted;
    private readonly byte[] encoded;
    private readonly Regex? member;

    public ResxLookup(string key, IReadOnlySet<string> resourceClasses)
    {
        this.key = key;
        quoted = $"\"{key}\"";
        encoded = Encoding.UTF8.GetBytes(key);
        member = Member(key, resourceClasses);
        Need = new([Trigram.Of([quoted]), .. resourceClasses.Select(name => Trigram.Of([name, key]))]);
    }

    public SearchNeed Need { get; }

    public bool MayBeIn(ReadOnlySpan<byte> content) => content.IndexOf(encoded) >= 0;

    public List<ResxUsage> In(ReadOnlySpan<char> text, string relative)
    {
        List<ResxUsage> found = [];

        if (key.AsSpan().IndexOfAny('\r', '\n') >= 0)
            return found;

        var line = new TextLine(text);

        for (var next = text.IndexOf(key, StringComparison.Ordinal); next >= 0; next = line.After(key))
        {
            line.MoveTo(next);

            if (Names(line.Text))
                found.Add(new(relative, line.Number, Form(line.Text), Confidence.Heuristic));
        }

        return found;
    }

    private bool Names(ReadOnlySpan<char> line) =>
        line.Contains(quoted, StringComparison.Ordinal) || member?.IsMatch(line) is true;

    private string Form(ReadOnlySpan<char> line) => line switch
    {
        _ when line.Contains("x:Uid=", StringComparison.Ordinal) => "x:Uid",
        _ when line.Contains("GetString", StringComparison.Ordinal) => "GetString",
        _ when line.Contains("ocalizer[", StringComparison.Ordinal) => "localizer[]",
        _ when line.Contains(quoted, StringComparison.Ordinal) => "literal",
        _ => "member",
    };

    private static Regex? Member(string key, IReadOnlySet<string> resourceClasses) => resourceClasses.Count is 0
        ? null
        : new($@"\b(?:{string.Join('|', resourceClasses.Select(Regex.Escape))})\s*\.\s*{Regex.Escape(key)}\b", RegexOptions.None, Limit);
}
