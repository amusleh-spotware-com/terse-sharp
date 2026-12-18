using System.Runtime.CompilerServices;

namespace TerseSharp.Core;

internal static class CutCandidates
{
    public static string Line(ReadOnlySpan<char> before, ReadOnlySpan<char> after) =>
        SkillBudget.Used(after) > SkillBudget.Tokens ? Scanned(before, after) : string.Empty;

    private static string Scanned(ReadOnlySpan<char> before, ReadOnlySpan<char> after)
    {
        var prefix = before.CommonPrefixLength(after);
        var suffix = FormatService.CommonSuffixLength(before[prefix..], after[prefix..]);
        var scan = new Scan(LineOf(after, prefix), LineOf(after, Math.Max(prefix, after.Length - suffix - 1)));

        foreach (var line in after.EnumerateLines())
        {
            if (!scan.Take(line))
                break;
        }

        return scan.Rendered();
    }

    private static int LineOf(ReadOnlySpan<char> text, int offset) => text[..offset].Count('\n') + 1;

    private readonly record struct Block(int First, int Last, int Characters);

    private struct Scan(int start, int end)
    {
        private int number;
        private bool fenced;
        private Block open;
        private Block first;
        private Block second;
        private Block third;

        public bool Take(ReadOnlySpan<char> line)
        {
            number++;

            if (DocumentOutline.IsFence(line))
                fenced = !fenced;

            if (fenced || !DocumentOutline.IsHeading(line))
                return Grow(line);

            return Heading();
        }

        public string Rendered()
        {
            Close();

            return first.Characters is 0 ? string.Empty : Format();
        }

        private bool Heading()
        {
            Close();

            if (number <= start)
                (first, second, third) = (default, default, default);

            return number <= end;
        }

        private bool Grow(ReadOnlySpan<char> line)
        {
            var blank = line.IsWhiteSpace();

            if (!fenced && (blank || StartsItem(line)))
                Close();

            if (!blank)
                open = new(open.Characters is 0 ? number : open.First, number, open.Characters + SkillBudget.Characters(line));

            return true;
        }

        private void Close()
        {
            Offer(open);
            open = default;
        }

        private void Offer(Block block)
        {
            if (block.Characters <= third.Characters)
                return;

            third = block;

            if (third.Characters > second.Characters)
                (second, third) = (third, second);

            if (second.Characters > first.Characters)
                (first, second) = (second, first);
        }

        private readonly string Format()
        {
            var text = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
            text.AppendLiteral("\ncut candidates:");
            Append(ref text, first, " L");
            Append(ref text, second, ", L");
            Append(ref text, third, ", L");

            return text.ToStringAndClear();
        }

        private static void Append(ref DefaultInterpolatedStringHandler text, Block block, string separator)
        {
            if (block.Characters is 0)
                return;

            text.AppendLiteral(separator);
            text.AppendFormatted(block.First);
            text.AppendLiteral("-");
            text.AppendFormatted(block.Last);
            text.AppendLiteral(" ~");
            text.AppendFormatted(SkillBudget.Estimated(block.Characters));
            text.AppendLiteral(" tok");
        }

        private static bool StartsItem(ReadOnlySpan<char> line) => line.TrimStart() is ['-' or '*' or '|', ' ', ..];
    }
}
