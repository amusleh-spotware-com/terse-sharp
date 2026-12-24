using System.Reflection;
using TerseSharp.Core;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class SurfaceBudgetE2ETests(TerseServerFixture server)
{
    private const string Suffix = "Headroom";

    [Fact]
    public async Task EveryPinnedHeadroom_NamesAnAdvertisedTool_AndHoldsOnTheRunningSurface()
    {
        await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);

        var text = await server.CallAsync("workspace_status", new() { ["tools"] = true });
        var pinned = Pinned();

        Assert.True(pinned.Count >= 3, "the headroom census found fewer than the three pinned tools, so it went vacuous");

        foreach (var (tool, headroom) in pinned)
            Assert.InRange(Priced(text, tool), 1, headroom);
    }

    private static Dictionary<string, int> Pinned() =>
        typeof(ToolSurfaceBudget).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.IsLiteral && field.Name.EndsWith(Suffix, StringComparison.Ordinal))
            .ToDictionary(static field => Snake(field.Name[..^Suffix.Length]), static field => (int)field.GetRawConstantValue()!, StringComparer.Ordinal);

    private static string Snake(string pascal) =>
        string.Concat(pascal.Select(static (letter, index) => index > 0 && char.IsAsciiLetterUpper(letter)
            ? "_" + char.ToLowerInvariant(letter).ToString(CultureInfo.InvariantCulture)
            : char.ToLowerInvariant(letter).ToString(CultureInfo.InvariantCulture)));

    private static int Priced(string text, string tool)
    {
        var line = text.Split('\n').Select(static row => row.Trim()).First(row => row.StartsWith(tool + " ", StringComparison.Ordinal));

        return int.Parse(line.AsSpan(tool.Length + 1), CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData("get_symbol_source", "path", "resolved inside it first")]
    [InlineData("get_symbol_source", "ref", "requires path=")]
    [InlineData("get_symbol_source", "comments", "false drops them")]
    [InlineData("get_symbol", "path", "resolved inside it first")]
    [InlineData("get_type_outline", "path", "resolved inside it first")]
    [InlineData("get_type_outline", "parameterNames", "about an eighth of the response")]
    [InlineData("get_file_outline", "parameterNames", "about an eighth of the response")]
    [InlineData("get_file_outline", "ref", "Applies to every path")]
    [InlineData("search_text", "word", "neither side is a letter, digit or underscore")]
    [InlineData("search_text", "containers", "Name the C# declaration each hit sits in")]
    [InlineData("search_regex", "matchesOnly", "Print the matched span instead of the whole line")]
    [InlineData("search_regex", "countOnly", "One line per file")]
    public async Task AFactAParameterStates_IsNotRepeatedInTheToolsOwnDescription(string name, string parameter, string fact)
    {
        var tools = await server.Client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        var tool = tools.Single(candidate => candidate.Name == name);
        var stated = tool.JsonSchema.GetProperty("properties").GetProperty(parameter).GetProperty("description").GetString();

        Assert.Contains(fact, stated, StringComparison.Ordinal);
        Assert.DoesNotContain(parameter + "=", tool.Description, StringComparison.Ordinal);
    }
}
