using System.Text;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class ResultCeilingE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task Analyze_WithMaxResultsAboveAThousand_ListsEveryFinding()
    {
        const string Probe = "src/Fixture.Trading/CeilingProbe.cs";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = UnusedFields(1200), ["force"] = true, ["allowErrors"] = true, ["allowPolicy"] = true });

        try
        {
            var text = await server.CallAsync("analyze", new() { ["path"] = Probe, ["ids"] = "CS0169", ["includeDeadCode"] = false, ["maxResults"] = 5000 });

            Assert.StartsWith("1200 diagnostics, one record per id and message", text, StringComparison.Ordinal);
            Assert.Contains("CeilingProbe.held1199", text, StringComparison.Ordinal);
            Assert.DoesNotContain("truncated", text, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    private static string UnusedFields(int count)
    {
        var source = new StringBuilder("namespace Fixture.Trading;\n\npublic sealed class CeilingProbe\n{\n", count * 32);

        for (var index = 0; index < count; index++)
            source.Append(CultureInfo.InvariantCulture, $"    private int held{index};\n");

        return source.Append("}\n").ToString();
    }
}
