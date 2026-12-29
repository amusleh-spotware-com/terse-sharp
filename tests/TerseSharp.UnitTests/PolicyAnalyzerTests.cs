using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyAnalyzerTests
{
    [Fact]
    public async Task ApplyAsync_ForAnIdThePolicyRejects_RollsTheEditBackWithTheAnalyzersOwnMessage()
    {
        using var workspace = await OpenAsync("""{"policy":{"analyzers":{"CA1822":"reject"}}}""");

        var result = await AddAsync(workspace, "public int Balance() => 1;");

        Assert.Equal(TerseErrorCode.PolicyViolation, result.Error?.Code);
        Assert.Contains("CA1822", result.Error!.Message, StringComparison.Ordinal);
        Assert.Contains("OrderService.Balance  Member 'Balance' does not access instance data and can be marked as static", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("fix: ", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_ForAnIdAlreadyInTheFile_ChargesOnlyTheMemberTheEditAdds()
    {
        using var workspace = await OpenAsync("""{"policy":{"analyzers":{"CA1822":"warn"}}}""");

        Assert.True((await AddAsync(workspace, "public int Balance() => 1;")).IsOk);

        var result = await AddAsync(workspace, "public int Total() => 2;");

        Assert.Contains("WARNING policy  CA1822", result.Value!, StringComparison.Ordinal);
        Assert.Contains("OrderService.Total", result.Value, StringComparison.Ordinal);
        Assert.DoesNotContain("OrderService.Balance", result.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_WithNoPolicySection_RunsNoAnalyzer()
    {
        using var workspace = await OpenAsync("{}");

        Assert.DoesNotContain("policy", (await AddAsync(workspace, "public int Tally(System.Collections.Generic.List<int> items) => System.Linq.Enumerable.Count(items);")).Value!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_WithAnEmptyPolicy_ReportsAnIdOfItsGroupsThatABuildNeverShows()
    {
        using var workspace = await OpenAsync("""{"policy":{}}""");

        var result = await AddAsync(workspace, "public static bool HasAny(System.Collections.Generic.List<int> items) => System.Linq.Enumerable.Any(items);");

        Assert.Contains("WARNING policy  CA1860", result.Value!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_ForAFoldedCaseComparison_IsReportedInMemoryAndSilentInsideAQuery()
    {
        using var workspace = await OpenAsync("""{"policy":{"analyzers":{"CA1862":"warn"}}}""");

        var query = await AddAsync(workspace, "public static object Queried(System.Linq.IQueryable<string> names) => System.Linq.Queryable.Where(names, name => name.ToLower() == \"a\");");
        var memory = await AddAsync(workspace, "public static bool Compared(string name) => name.ToLower() == \"a\";");

        Assert.DoesNotContain("CA1862", query.Value!, StringComparison.Ordinal);
        Assert.Contains("CA1862", memory.Value!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ApplyAsync_ForIdsAnEditCannotJudge_NamesEachWithItsReason()
    {
        using var workspace = await OpenAsync("""{"policy":{"analyzers":{"ZZ9999":"warn","CA1812":"warn"}}}""");

        var result = await AddAsync(workspace, "public int Balance() => 1;");

        Assert.Contains("NOTE policy  not judged: ZZ9999 - no analyzer Fixture.Trading references declares them", result.Value!, StringComparison.Ordinal);
        Assert.Contains("NOTE policy  not judged on an edit: CA1812 - only a whole compilation reports them; analyze ids=CA1812 judges them", result.Value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CA1859", "private static System.Collections.Generic.IReadOnlyList<int> Rows() => new System.Collections.Generic.List<int>(); public static int RowCount() => Rows().Count;")]
    [InlineData("CA1861", "public static string Joined() => string.Join(',', new[] { \"a\", \"b\" });")]
    [InlineData("CA1870", "public static int Vowel(string text) => text.IndexOfAny(new[] { 'a', 'b', 'c', 'd', 'e', 'f' });")]
    public async Task ApplyAsync_ForAnIdThatOnlyFailsABuildWithWarningsAsErrors_NamesItOnTheEdit(string id, string declaration)
    {
        using var workspace = await OpenAsync("{\"policy\":{\"analyzers\":{\"" + id + "\":\"reject\"}}}");

        var result = await AddAsync(workspace, declaration);

        Assert.Equal(TerseErrorCode.PolicyViolation, result.Error?.Code);
        Assert.Contains(id, result.Error?.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"policy":{"analyzers":{"CA1002":"warn"}}}""", true)]
    [InlineData("""{"policy":{}}""", false)]
    public async Task AnalyzeAsync_ForAnIdOnlyThePolicyTurnsOn_FindsWhatAnEditReports(string policy, bool isFound)
    {
        using var workspace = await OpenAsync(policy);

        var edit = await AddAsync(workspace, "public static System.Collections.Generic.List<int> Totals() => [];");
        var report = await AnalysisService.AnalyzeAsync(
            workspace.Workspace,
            workspace.Files.OrderServicePath,
            Microsoft.CodeAnalysis.DiagnosticSeverity.Info,
            ["CA1002"],
            includeDeadCode: false,
            maxResults: 200,
            sinceLast: false,
            changed: false,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(isFound, edit.Value!.Contains("WARNING policy  CA1002", StringComparison.Ordinal));
        Assert.Equal(isFound, report.Contains("CA1002 info", StringComparison.Ordinal));
    }

    [Fact]
    public async Task IntroducedAsync_PastItsBudget_SaysHowManyIdsItDidNotJudge()
    {
        using var workspace = await OpenAsync("{}");
        var solution = workspace.Workspace.Solution;
        var project = solution.Projects.First(static candidate => candidate.Name is "Fixture.Trading");
        var target = new PolicyTarget(solution, [.. project.DocumentIds], workspace.Workspace.Root);
        var options = PolicySettings.Parse("""{"policy":{"groups":{"performance":"off"},"analyzers":{"CA1822":"warn"}}}""");
        var declared = ProjectDiagnostics.Descriptors(project).Select(static descriptor => descriptor.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count(options.AnalyzerActions().ContainsKey);

        var scan = await PolicyAnalyzers.IntroducedAsync(target, target, options, TimeSpan.Zero, TestContext.Current.CancellationToken);

        Assert.Empty(scan.Findings);
        Assert.InRange(declared, 1, options.AnalyzerActions().Count - 1);
        Assert.Equal(declared.ToString(System.Globalization.CultureInfo.InvariantCulture) + " analyzer id(s) not judged on this edit - they passed the 0 s budget in Fixture.Trading, which is said once per project; analyze ids= judges the ids you name", Assert.Single(scan.Notes));
    }

    private static async Task<TemporaryWorkspace> OpenAsync(string policy)
    {
        var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);

        await File.WriteAllTextAsync(Path.Combine(workspace.Files.Root, TerseConfigFile.FileName), policy, TestContext.Current.CancellationToken);
        PolicyCache.Forget();

        return workspace;
    }

    private static async Task<Result<string>> AddAsync(TemporaryWorkspace workspace, string declaration)
    {
        var project = workspace.Workspace.Solution.Projects.First(static candidate => candidate.Name is "Fixture.Trading");
        var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);

        return await SymbolEditService.AddMemberAsync(
            workspace.Workspace,
            compilation!.GetTypeByMetadataName("Fixture.Trading.OrderService")!,
            declaration,
            new EditOptions("add_member", DryRun: false, AllowErrors: false),
            TestContext.Current.CancellationToken);
    }
}
