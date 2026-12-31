using System.Text.Json;
using System.Xml.Linq;

namespace TerseSharp.UnitTests;

public sealed class McpListingTests
{
    private const string ServerName = "io.github.amusleh-spotware-com/terse-sharp";
    private const int LongestRegistryDescription = 100;

    private static Task<string> TextAsync(params string[] segments) =>
        File.ReadAllTextAsync(Path.Combine([Fixtures.RepositoryRoot, .. segments]), TestContext.Current.CancellationToken);

    private static async Task<JsonElement> JsonAsync(params string[] segments) =>
        JsonElement.Parse(await TextAsync(segments));

    [Fact]
    public async Task Package_CarriesTheMcpServerTypeAndItsManifest_SoNuGetListsIt()
    {
        var project = XDocument.Parse(await TextAsync("src", "TerseSharp.Server", "TerseSharp.Server.csproj"));
        var manifest = Assert.Single(project.Descendants("None"), item => string.Equals((string?)item.Attribute("Include"), ".mcp/server.json", StringComparison.Ordinal));

        Assert.Equal("McpServer", Assert.Single(project.Descendants("PackageType")).Value);
        Assert.Equal("true", (string?)manifest.Attribute("Pack"));
        Assert.Equal("/.mcp/", (string?)manifest.Attribute("PackagePath"));
    }

    [Fact]
    public async Task Manifest_NamesTheServerThePackageReadmeClaims_SoTheRegistryAcceptsIt()
    {
        var manifest = await JsonAsync("src", "TerseSharp.Server", ".mcp", "server.json");
        var package = Assert.Single(manifest.GetProperty("packages").EnumerateArray());

        Assert.Equal(ServerName, manifest.GetProperty("name").GetString());
        Assert.InRange(manifest.GetProperty("description").GetString()!.Length, 1, LongestRegistryDescription);
        Assert.Equal("nuget", package.GetProperty("registryType").GetString());
        Assert.Equal("TerseSharp", package.GetProperty("identifier").GetString());
        Assert.Contains($"<!-- mcp-name: {ServerName} -->", await TextAsync("NUGET_README.md"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReleaseWorkflow_StampsTheManifestBeforePacking_AndPublishesItAfterNuGet()
    {
        var workflow = await TextAsync(".github", "workflows", "release.yml");
        var jobs = workflow.Split("\n  registry:", 2);

        Assert.InRange(jobs[0].IndexOf(".packages[].version = $version", StringComparison.Ordinal), 0, jobs[0].IndexOf("dotnet pack", StringComparison.Ordinal));
        Assert.Contains("dotnet nuget push", jobs[0], StringComparison.Ordinal);
        Assert.Contains("needs: release", jobs[1], StringComparison.Ordinal);
        Assert.Contains("needs.release.outputs.listed == 'true' && !contains(github.event.inputs.tag || github.ref_name, '-')", jobs[1], StringComparison.Ordinal);
        Assert.Contains("id-token: write", jobs[1], StringComparison.Ordinal);
        Assert.Contains("publish --skip-existing", jobs[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Marketplace_PointsAtThePluginThatStartsTheServer()
    {
        var entry = Assert.Single((await JsonAsync(".claude-plugin", "marketplace.json")).GetProperty("plugins").EnumerateArray());
        var plugin = await JsonAsync("plugin", ".claude-plugin", "plugin.json");
        var server = plugin.GetProperty("mcpServers").GetProperty("terse-sharp");

        Assert.Equal("./plugin", entry.GetProperty("source").GetString());
        Assert.Equal(entry.GetProperty("name").GetString(), plugin.GetProperty("name").GetString());
        Assert.Equal("terse", server.GetProperty("command").GetString());
        Assert.Equal("serve", Assert.Single(server.GetProperty("args").EnumerateArray()).GetString());
    }
}
