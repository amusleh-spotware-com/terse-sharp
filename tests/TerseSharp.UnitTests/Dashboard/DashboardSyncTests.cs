using System.Text.RegularExpressions;
using TerseSharp.Core;
using TerseSharp.Dashboard.Charts;
using TerseSharp.Server;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed partial class DashboardSyncTests
{
    private static readonly string Pages = Path.Combine(Fixtures.RepositoryRoot, "src", "TerseSharp.Dashboard");
    private static readonly string BrowserTests = Path.Combine(Fixtures.RepositoryRoot, "tests", "TerseSharp.DashboardTests");

    private static readonly string[] AnswersWithoutAKnownBuiltInCost =
    [
        "get_type_outline", "search_symbols", "find_usages", "find_implementations", "find_registrations", "list_endpoints",
        "find_files", "search_text", "search_regex", "changed_files", "diff_symbols", "diff_text", "history",
        "analyze", "get_diagnostics", "gate", "format", "cleanup",
        "xaml_names", "xaml_resources", "xaml_resolve", "xaml_styles", "xaml_bindings", "xaml_validate", "xaml_find", "xaml_localization",
        "razor_component", "razor_find", "razor_bindings", "razor_validate",
        "resx_files", "resx_find", "resx_usages", "resx_validate",
        "solution_projects", "project_properties", "package_list", "clean",
    ];

    private static readonly string[] ServerHousekeeping =
        ["load_workspace", "workspace_status", "list_workspaces", "unload_workspace", "list_projects"];

    private static readonly string[] Writers =
    [
        "replace_symbol_body", "replace_symbol", "add_member", "delete_symbol", "rename_symbol", "extract_interface", "move_type_to_file",
        "move_type_to_namespace", "change_signature", "undo_last_change", "write_text", "edit_text",
        "solution_add_project", "solution_remove_project", "project_create", "project_set_property", "project_add_reference", "project_remove_reference", "package_add", "package_remove",
        "xaml_set_property", "xaml_add_element", "xaml_remove_element",
        "razor_set_attribute", "razor_add_element", "razor_remove_element", "razor_set_directive",
        "resx_set", "resx_remove", "resx_rename",
    ];

    private static readonly TerseErrorCode[] PlainFailures =
    [
        TerseErrorCode.WorkspaceNotLoaded, TerseErrorCode.WorkspaceNotFound, TerseErrorCode.SymbolNotFound, TerseErrorCode.DocumentNotFound,
        TerseErrorCode.ProjectNotFound, TerseErrorCode.InvalidArgument, TerseErrorCode.Cancelled, TerseErrorCode.Internal, TerseErrorCode.Transient,
        TerseErrorCode.UnsupportedRunner, TerseErrorCode.RunInFlight, TerseErrorCode.FileLocked, TerseErrorCode.Timeout, TerseErrorCode.RunNotFound,
        TerseErrorCode.Incomplete, TerseErrorCode.SdkNotFound, TerseErrorCode.ToolchainMismatch, TerseErrorCode.InsufficientMemory,
    ];

    [Fact]
    public void EveryTool_IsMeasuredForSavings_OrListedHereAsNotMeasured()
    {
        string[] measured = [.. ToolGroups.Tools.Where(SavingsLedger.Measures)];

        Assert.NotEmpty(measured);
        Assert.Equal(
            ToolGroups.Tools.Order(StringComparer.Ordinal),
            measured.Concat(AnswersWithoutAKnownBuiltInCost).Concat(ServerHousekeeping).Concat(Writers).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryErrorCode_CountsAsPrevented_OrIsListedHereAsAPlainFailure()
    {
        TerseErrorCode[] prevented = [.. Enum.GetValues<TerseErrorCode>().Where(static code => code is TerseErrorCode.CompileRegression or TerseErrorCode.PolicyViolation || UsageFigures.Refused(code.ToString()))];

        Assert.Equal(Enum.GetValues<TerseErrorCode>().Order(), prevented.Concat(PlainFailures).Order());
    }

    [Fact]
    public void EveryPolicyRule_HasItsKeyItsGroupAndItsSecurityMark()
    {
        Assert.All(PolicyRules.All, static rule =>
        {
            var identity = RuleCatalog.Identified(rule.Id);

            Assert.Equal(rule.Key, identity.Key);
            Assert.Equal(PolicyGroups.All.FirstOrDefault(info => info.Group == rule.Group)?.Key ?? "structure", identity.Group);
            Assert.Equal(rule.Group is PolicyGroup.Security, identity.Security);
        });
        Assert.All(PolicyGroups.All.Single(static info => info.Group is PolicyGroup.Security).Analyzers, static id => Assert.True(RuleCatalog.Identified(id).Security));
    }

    [Fact]
    public async Task EveryEndpoint_IsUsedByAPage_AndEveryAddressAPageAsksForExists()
    {
        var served = Matches(Endpoint, await File.ReadAllTextAsync(Path.Combine(Fixtures.RepositoryRoot, "src", "TerseSharp.Server", "Dashboard", "DashboardApi.cs"), TestContext.Current.CancellationToken));
        var asked = Matches(Asked, await SourcesAsync(Pages));

        Assert.True(served.Length >= 10);
        Assert.Equal(served, asked);
    }

    [Fact]
    public void EveryFigureTheServerSends_IsReadByAPage()
    {
        var configuration = Path.GetFileName(Path.GetDirectoryName(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)));
        var getters = ContractGetters.Read(Path.Combine(Pages, "bin", configuration ?? string.Empty, "net11.0", "TerseSharp.Dashboard.dll"));

        Assert.True(getters.Used.Count > 80);
        Assert.Contains("RuleUsage.Rejected", getters.Used);
        Assert.Equal([], getters.Unused);
    }

    [Fact]
    public async Task EveryPartOfAPage_IsExercisedByABrowserTest()
    {
        var tests = Literal.Matches(await SourcesAsync(BrowserTests)).Select(static match => match.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);
        string[] parts = [.. PageParts.In(await SourcesAsync(Pages))];

        Assert.True(parts.Length > 90);
        Assert.Equal([], parts.Where(part => !PageParts.IsNamed(part, tests)));
    }

    [Fact]
    public async Task EveryTile_IsExplainedInOneShortSentenceOrTwo()
    {
        Definition[] all = [.. Definitions.Overview, .. Definitions.CallList, .. Definitions.Sessions, .. Definitions.Repositories, .. Definitions.OneRepository, .. Definitions.Protection];
        var labels = Matches(TileLabel, await SourcesAsync(Pages));

        Assert.True(labels.Length >= 12);
        Assert.All(labels, label => Assert.Contains(all, entry => string.Equals(entry.Figure, label, StringComparison.Ordinal)));
        Assert.All(all, static entry => Assert.InRange(entry.Meaning.Length, 10, 200));
    }

    [Theory]
    [InlineData("ci.yml")]
    [InlineData("release.yml")]
    public async Task TheBrowserTests_RunOnEveryWorkflow_ButNeverBesideTheOtherSuites(string workflow)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(Fixtures.RepositoryRoot, ".github", "workflows", workflow), TestContext.Current.CancellationToken);
        string[] runs = [.. text.Split('\n').Where(static line => line.Contains("run: dotnet test", StringComparison.Ordinal))];

        Assert.Equal(2, runs.Length);
        Assert.Single(runs, static run => run.Contains("TerseSharp.slnx", StringComparison.Ordinal) && run.Contains("FullyQualifiedName!~TerseSharp.DashboardTests", StringComparison.Ordinal));
        Assert.Single(runs, static run => run.Contains("tests/TerseSharp.DashboardTests/TerseSharp.DashboardTests.csproj", StringComparison.Ordinal));
    }

    [Fact]
    public void PageParts_AreWholeTestIds_SoAShortNameNeverHidesInALongerOne()
    {
        string[] parts = [.. PageParts.In("""<StatTile Label="x" Name="in" /><ChartCard Name="time"><i data-testid="@($"heat-{Day}")"></i><b data-testid="tip"></b><Segmented Name="kind" /><ConfirmButton Name="wipe" /><EmptyState Name="none" />""")];

        Assert.Equal(["card-time", "heat-", "kind-", "none", "table-time", "tile-in", "tip", "wipe", "wipe-no", "wipe-yes"], parts);
        Assert.False(PageParts.IsNamed("tile-in", ["in", "tile-input"]));
        Assert.False(PageParts.IsNamed("heat-", ["heat"]));
        Assert.True(PageParts.IsNamed("heat-", ["heat-{day}"]));
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("NUGET_README.md")]
    public async Task TheDocs_NameEveryPageAndEveryDashboardCommand(string document)
    {
        var text = await File.ReadAllTextAsync(Path.Combine(Fixtures.RepositoryRoot, document), TestContext.Current.CancellationToken);
        var pages = Matches(Place, await File.ReadAllTextAsync(Path.Combine(Pages, "Components", "Shell.razor"), TestContext.Current.CancellationToken));
        var command = DashboardCommand.Create();

        Assert.True(pages.Length >= 6);
        Assert.All(pages, page => Assert.Contains("**" + page + "**", text, StringComparison.Ordinal));
        Assert.All(command.Subcommands, part => Assert.Contains("terse dashboard " + part.Name, text, StringComparison.Ordinal));
        Assert.All(command.Options, option => Assert.Contains("`" + option.Name, text, StringComparison.Ordinal));
    }

    private static string[] Matches(Regex pattern, string text) =>
        [.. pattern.Matches(text).Select(static match => match.Groups["name"].Value).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    private static async Task<string> SourcesAsync(string folder)
    {
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(static path => Path.GetExtension(path) is ".razor" or ".cs")
            .Where(path => !IsOutput(Path.GetRelativePath(folder, path)));

        return string.Join('\n', await Task.WhenAll(files.Select(static path => File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))));
    }

    private static bool IsOutput(string relative) =>
        relative.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.Ordinal) || relative.StartsWith("obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal);

    [GeneratedRegex(@"<StatTile [^>]*?\bLabel=""(?<name>[^""]+)""")]
    private static partial Regex TileLabel { get; }

    [GeneratedRegex(@"""/api/(?<name>\w+)")]
    private static partial Regex Endpoint { get; }

    [GeneratedRegex(@"""api/(?<name>\w+)")]
    private static partial Regex Asked { get; }

    [GeneratedRegex(@"""(?<name>(?:[^""\\\r\n]|\\.)*)""")]
    private static partial Regex Literal { get; }

    [GeneratedRegex(@"new\(""(?<name>[A-Z]\w+)"", ""[a-z]*"", ""M")]
    private static partial Regex Place { get; }
}
