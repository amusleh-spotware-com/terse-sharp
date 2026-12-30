using System.Text;
using System.Text.RegularExpressions;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RegexLiteralsTests
{
    private const int Seed = 20261230;

    private static readonly string[] Atoms =
    [
        "a", "b", "c", "K", "s", "i", "ab", "bca", "cab", " ", "\\.", "\\w", "\\s", "\\d", "\\b", ".", "^", "$", "[ab]", "[^a]", "[a\\]c]", "[]a]", "[a-c-[b]]", "\\p{L}", "\\x61", "{", "\u212A", "\u00E9",
    ];

    private static readonly string[] Openings = ["(", "(?:", "(?<n>", "(?=", "(?!", "(?<=", "(?<!", "(?>", "(?i:"];

    private static readonly string[] Repeats = ["", "", "", "", "*", "+", "?", "{2}", "{0,1}", "{1,}", "{0}", "*?", "??", "+?", "{,2}"];

    private static readonly string[] TextPieces = ["a", "b", "c", "ab", "bca", "cab", "K", "k", "\u212A", "S", "I", "s", "i", " ", ".", "1", "]", "\n", "\u00E9", "{", "A", "BCA"];

    [Theory]
    [InlineData(@"class \w+OrderService\b", "class +OrderService")]
    [InlineData(@"new\s+Event<\w+Listener>", "new+Event<+Listener>")]
    [InlineData(@"(Foo|Bar)\(null", "Foo+(null | Bar+(null")]
    [InlineData(@"alpha|beta", "alpha | beta")]
    [InlineData(@"colou?r", "colo")]
    [InlineData(@"colou+rs", "colou+rs")]
    [InlineData(@"abx{0,3}cd", "ab+cd")]
    [InlineData(@"(optional)?needed", "needed")]
    [InlineData(@"needed(?=ahead)(?!never)", "needed")]
    [InlineData(@"[^\]a]tail", "tail")]
    [InlineData(@"(?i)fixme", "xme")]
    [InlineData(@"a\.b\(c\)", "a.b(c)")]
    [InlineData(@"alpha|", "alpha | ")]
    [InlineData(@"\w+", "")]
    [InlineData(@"\x41lpha", "")]
    [InlineData(@"(?<n>x)yz\k<n>", "")]
    [InlineData(@"(?n)alpha", "")]
    [InlineData(@"\<summary>alpha", "")]
    public void Of_ForAnExpression_NamesOnlyTheTextEveryMatchHolds(string pattern, string expected) =>
        Assert.Equal(expected, string.Join(" | ", RegexLiterals.Of(pattern).Select(static alternative => string.Join('+', alternative))));

    [Theory]
    [InlineData(60, "needed")]
    [InlineData(5_000, "")]
    public void Of_ForNestedGroups_ReadsAFewAndGivesUpOnThousands(int depth, string expected) =>
        Assert.Equal(expected, string.Concat(Assert.Single(RegexLiterals.Of(new string('(', depth) + "needed" + new string(')', depth)))));

    [Fact]
    public void MayMatch_ForGeneratedExpressionsAndTexts_NeverRulesOutAMatch()
    {
        var random = new Random(Seed);
        string[] texts = [.. Enumerable.Range(0, 60).Select(_ => Text(random))];
        ContentSketch[] sketches = [.. texts.Select(Drawn)];
        var ruledOut = 0;
        var matched = 0;

        for (var round = 0; round < 4000; round++)
        {
            var pattern = (random.Next(3) is 0 ? "(?i)" : string.Empty) + Pattern(random, 2);

            if (Compiled(pattern) is not { } expression)
                continue;

            var need = SearchNeed.Of([pattern], regex: true);

            for (var index = 0; index < texts.Length; index++)
            {
                var may = need.MayMatch(sketches[index]);
                var matches = IsMatch(expression, texts[index]);

                Assert.True(may || !matches, $"'{pattern}' matches '{texts[index]}' and the sketch ruled it out");
                ruledOut += may ? 0 : 1;
                matched += matches ? 1 : 0;
            }
        }

        Assert.InRange(ruledOut, 5_000, int.MaxValue);
        Assert.InRange(matched, 5_000, int.MaxValue);
    }

    private static Regex? Compiled(string pattern)
    {
        try
        {
            return new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.Multiline, TimeSpan.FromMilliseconds(50));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool IsMatch(Regex expression, string text)
    {
        try
        {
            return expression.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    private static string Pattern(Random random, int depth)
    {
        var text = new StringBuilder();

        for (var count = random.Next(1, 5); count > 0; count--)
        {
            var grouped = depth > 0 && random.Next(4) is 0;

            text.Append(grouped ? Openings[random.Next(Openings.Length)] + Pattern(random, depth - 1) + ")" : Atoms[random.Next(Atoms.Length)]);
            text.Append(Repeats[random.Next(Repeats.Length)]);
            text.Append(random.Next(6) is 0 ? "|" : string.Empty);
        }

        return text.ToString();
    }

    private static string Text(Random random)
    {
        var text = new StringBuilder();

        for (var count = random.Next(1, 14); count > 0; count--)
            text.Append(TextPieces[random.Next(TextPieces.Length)]);

        return text.ToString();
    }

    private static ContentSketch Drawn(string text)
    {
        var content = Encoding.UTF8.GetBytes(text);
        using var canvas = SketchCanvas.For(content.Length);

        canvas.Mark(content);

        return new(FileProof.Unproven, 0, canvas.Finished());
    }
}
