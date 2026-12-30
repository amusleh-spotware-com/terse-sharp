using System.Text.Json;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class TokenEstimateTests
{
    private const int Rounds = 200;

    [Theory]
    [InlineData("", 0)]
    [InlineData("word", 2)]
    [InlineData("orderService", 3)]
    [InlineData("HTTPServer", 3)]
    [InlineData("1234567", 5)]
    [InlineData("a b c", 4)]
    [InlineData("();", 1)]
    [InlineData("\n\n\n    ", 2)]
    [InlineData("supercalifragilistic", 5)]
    [InlineData("\u4f60\u597d\u4e16\u754c", 3)]
    [InlineData("\u041f\u0440\u0438\u0432\u0435\u0442", 2)]
    [InlineData("\u2192", 1)]
    [InlineData("\ud83d\ude00", 3)]
    public void Tokens_AreTheSumOfWordsDigitsSignsAndLines(string text, long expected) => Assert.Equal(expected, TextSize.Of(text).Tokens);

    [Fact]
    public async Task Estimate_StaysCloseToAPublicTokenizer_WhereFourCharactersDoNot()
    {
        var samples = await SamplesAsync();

        Assert.True(samples.Length >= 40);
        Assert.InRange((double)samples.Sum(static sample => sample.Estimated) / samples.Sum(static sample => sample.Tokens), 0.98, 1.02);
        Assert.InRange(samples.Average(static sample => Error(sample.Estimated, sample.Tokens)), 0, 0.055);
        Assert.All(samples.Where(static sample => !IsForeign(sample)), static sample => Assert.InRange(Error(sample.Estimated, sample.Tokens), 0, 0.15));
        Assert.All(samples.Where(IsForeign), static sample => Assert.InRange(Error(sample.Estimated, sample.Tokens), 0, 0.3));
        Assert.True(samples.Average(static sample => Error((sample.Characters + 3) / 4, sample.Tokens)) > 0.12);
    }

    [Fact]
    public async Task Estimate_AllocatesNothing()
    {
        var text = string.Concat((await SamplesAsync()).Select(static sample => sample.Text));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var total = 0L;

        for (var round = 0; round < Rounds; round++)
            total += TextSize.Of(text).Tokens;

        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
        Assert.Equal(TextSize.Of(text).Tokens * Rounds, total);
    }

    [Fact]
    public void ScanOfTwoParts_IsTheScanOfTheWhole()
    {
        var parts = new TokenScan();

        parts.Read("public int ");
        parts.Read("Count { get; }\n");

        Assert.Equal(TextSize.Of("public int Count { get; }\n").Tokens, parts.Tokens);
    }

    private static bool IsForeign(Sample sample) => sample.Kind.EndsWith("text", StringComparison.Ordinal);

    private static double Error(long estimated, long tokens) => Math.Abs((double)estimated / tokens - 1);

    private static async Task<Sample[]> SamplesAsync()
    {
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(Fixtures.RepositoryRoot, "tests", "TerseSharp.UnitTests", "Dashboard", "TokenSamples.json"), TestContext.Current.CancellationToken));

        return [.. document.RootElement.EnumerateArray().Select(static sample => new Sample(sample.GetProperty("kind").GetString() ?? string.Empty, sample.GetProperty("tokens").GetInt64(), sample.GetProperty("text").GetString() ?? string.Empty))];
    }

    private sealed record Sample(string Kind, long Tokens, string Text)
    {
        public long Characters => Text.Length;

        public long Estimated { get; } = TextSize.Of(Text).Tokens;
    }
}
