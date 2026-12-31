using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SectionSpliceTests
{
    private static readonly string[] Endings = ["\n", "\r\n"];
    private static readonly string[] Lines = ["", "  ", "text", "# One", "## Two", "### Three", "- item"];
    private static readonly string?[] Places = [null, "append", "prepend"];

    [Fact]
    public void Written_ForEverySectionOfRandomDocuments_IsWhatSplicingTheLinesGives()
    {
        var random = new Random(97);
        var compared = 0;

        for (var round = 0; round < 4000; round++)
        {
            var ending = Endings[random.Next(2)];
            var before = string.Join(ending, random.GetItems(Lines, random.Next(1, 14)));
            var text = random.Next(8) is 0 ? before.Insert(random.Next(before.Length + 1), "\r") : before;
            var added = string.Join(Endings[random.Next(2)], random.GetItems(Lines, random.Next(1, 4)));

            foreach (var section in DocumentOutline.Headings(text))
            {
                foreach (var place in Places)
                {
                    AssertSame(text, new(section, null), added, place);
                    AssertSame(text, new(section, "#### New"), added, place);
                    compared++;
                }
            }
        }

        Assert.True(compared > 5000);
    }

    private static void AssertSame(string before, SectionTarget target, string added, string? place) =>
        Assert.Equal(Spliced(before, target, added, place), SectionSplice.Written(before, target, added, place));

    private static string Spliced(string before, SectionTarget target, string newText, string? place)
    {
        var ending = LineEndings.Dominant(before);
        var lines = before.ReplaceLineEndings(ending).Split(ending);
        var added = newText.ReplaceLineEndings(ending).Split(ending);
        var spot = Placed(lines, target.Section, target.Created is null ? place : "append");

        return string.Join(ending, [.. lines.Take(spot.Keep), .. Lead(target.Created, place is "append" && DocumentOutline.IsHeading(added[0])), .. added, .. lines.Skip(spot.Resume)]);
    }

    private static string[] Lead(string? created, bool isHeaded) => (created, isHeaded) switch
    {
        ({ } heading, _) => ["", heading, ""],
        (_, true) => [""],
        _ => [],
    };

    private static Spot Placed(string[] lines, DocumentSection section, string? place) => place switch
    {
        "prepend" => new(section.StartLine, section.StartLine),
        "append" => Appended(section.StartLine + Enumerable.Range(section.StartLine, section.EndLine - section.StartLine).Reverse().SkipWhile(line => string.IsNullOrWhiteSpace(lines[line])).Count()),
        _ => new(section.StartLine - 1, section.EndLine),
    };

    private static Spot Appended(int line) => new(line, line);

    private readonly record struct Spot(int Keep, int Resume);
}
