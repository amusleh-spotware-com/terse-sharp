namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class GeneratedPartE2ETests
{
    private const string Codes = "using System.Text.RegularExpressions;\n\nnamespace Fixture.Trading;\n\npublic static partial class Codes\n{\n    public static bool Holds(string text) => Code().IsMatch(text);\n\n    [GeneratedRegex(\"^[a-z]+$\")]\n    private static partial Regex Code();\n}\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetSymbolSource_ForATypeAGeneratorCompletes_PrintsTheWrittenPartAndNamesTheGeneratedOne()
    {
        await using var solution = await TerseTempSolution.StartAsync(watch: true, Token, SeededAsync);

        var text = await solution.CallAsync("get_symbol_source", new() { ["symbolId"] = "Fixture.Trading.Codes", ["verbose"] = true });

        Assert.Contains("public static bool Holds(string text) => Code().IsMatch(text);", text, StringComparison.Ordinal);
        Assert.Matches(@"RegexGenerator\.g\.cs:\d+-\d+  generated, \d+ line\(s\) not shown", text);
        Assert.DoesNotContain("GeneratedCodeAttribute", text, StringComparison.Ordinal);
    }

    private static Task SeededAsync(string root) => File.WriteAllTextAsync(Path.Combine(root, "src", "Fixture.Trading", "Codes.cs"), Codes, Token);
}
