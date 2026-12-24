using System.Text;
using System.Text.RegularExpressions;

namespace TerseSharp.Server;

internal static partial class FolderRuleDigest
{
    internal const int WholeUpTo = 6_000;

    private const int LongestDigest = 40_000;

    private const int WorthwhilePercent = 75;

    private const string Fence = "```";

    private const string Marker = "digest of ";

    public static string Condensed(string rule, string content)
    {
        if (content.Length <= WholeUpTo)
            return content;

        var digest = Collected(content);

        return digest.Length is 0 or > LongestDigest || digest.Length > content.Length / 100 * WorthwhilePercent
            ? content
            : digest.Append(CultureInfo.InvariantCulture, $"{Marker}{content.Length} characters: headings, rule sections and every paragraph, item or table that states a rule - read_text path=\"{rule}\" verbose=true is the whole text").ToString();
    }

    public static bool IsDigest(ReadOnlySpan<char> body) => body[(body.LastIndexOf('\n') + 1)..].StartsWith(Marker, StringComparison.Ordinal);

    private static StringBuilder Collected(string content)
    {
        var digest = new StringBuilder(content.Length / 2);
        var section = default(Section);
        var lead = default(Lead);

        foreach (var block in Blocks(content))
        {
            section = section.Entered(block);
            lead = lead.Next(block);

            if (section.NamesRules || block.IsHeading || lead.Active)
                digest.Append(block.Text).Append('\n');
        }

        return digest;
    }

    private readonly record struct Lead(bool Active, int Indent, bool Introduces)
    {
        public Lead Next(Block block) => block switch
        {
            { IsHeading: true } => default,
            _ when Active && Covers(block) => this,
            _ when block.Numbered || StatesARule().IsMatch(block.Text) => new(true, block.IsItem ? block.Indent : -1, block.IsItem || block.Text.AsSpan().TrimEnd("*_ ").EndsWith(':')),
            _ => default,
        };

        private bool Covers(Block block) => Introduces && block.Indent > Indent && (Indent >= 0 || block.IsEnumeration);
    }

    private static List<Block> Blocks(string content)
    {
        var blocks = new List<Block>();
        var open = new StringBuilder();
        var fenced = false;

        foreach (var line in content.AsSpan().EnumerateLines())
        {
            var trimmed = line.TrimEnd();
            var fence = trimmed.TrimStart().StartsWith(Fence, StringComparison.Ordinal);

            if (!fenced && !fence && (trimmed.IsEmpty || Level(trimmed) > 0 || OpensAnItem(trimmed)))
                Close(open, blocks);

            if (!trimmed.IsEmpty || fenced)
                open.Append(open.Length is 0 ? string.Empty : "\n").Append(trimmed);

            if (!fenced && Level(trimmed) > 0)
                Close(open, blocks);

            fenced ^= fence;
        }

        Close(open, blocks);

        return blocks;
    }

    private static void Close(StringBuilder open, List<Block> blocks)
    {
        if (open.Length > 0)
            blocks.Add(new Block(open.ToString()));

        open.Clear();
    }

    private readonly record struct Block(string Text)
    {
        public int Level => Level(Text);

        public bool IsHeading => Level > 0;

        public int Indent => Text.AsSpan().IndexOfAnyExcept(' ', '\t');

        public bool IsItem => OpensAnItem(Text);

        public bool IsEnumeration => IsItem || Text.AsSpan().TrimStart() is ['|' or '`', ..];

        public bool Numbered => IsNumbered(Text.AsSpan().TrimStart());
    }

    private readonly record struct Section(int RuleLevel)
    {
        public bool NamesRules => RuleLevel > 0;

        public Section Entered(Block block) => block.Level switch
        {
            0 => this,
            var level when RuleLevel > 1 && level > RuleLevel => this,
            var level => new(RuleHeading().IsMatch(block.Text) ? level : 0),
        };
    }

    private static int Level(ReadOnlySpan<char> line)
    {
        var marks = line.IndexOfAnyExcept('#');

        return marks > 0 && line[marks] is ' ' ? marks : 0;
    }

    private static bool OpensAnItem(ReadOnlySpan<char> line) =>
        line.TrimStart() is ['-' or '*' or '+', ' ', ..] || IsNumbered(line.TrimStart());

    private static bool IsNumbered(ReadOnlySpan<char> line)
    {
        var digits = line.IndexOfAnyExceptInRange('0', '9');

        return digits > 0 && line[digits] is '.' or ')';
    }

    [GeneratedRegex(@"\b(?:rules?|hard gates?|must|never|banned|forbidden|mandatory|required|conventions?)\b|\uD83D\uDEAB", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RuleHeading();

    [GeneratedRegex(@"\b(?:must(?:n't)?|never|always|only|avoid|forbid(?:den|s)?|bann?(?:ed|s)?|mandatory|requires?|required|shall|cannot|can't|don't|do not|does not|not allowed|instead of|prefer)\b|\uD83D\uDEAB|\u274C", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StatesARule();
}
