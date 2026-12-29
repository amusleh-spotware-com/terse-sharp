using Microsoft.CodeAnalysis;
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

        Assert.Contains("NOTE policy  ZZ9999 is declared by no analyzer this project references, so it was not judged", result.Value!, StringComparison.Ordinal);
        Assert.Contains("NOTE policy  CA1812 is reported only when a whole compilation ends, so an edit cannot judge it - analyze does", result.Value, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IntroducedAsync_PastItsBudget_SaysHowManyIdsItDidNotJudge()
    {
        using var workspace = await OpenAsync("{}");
        var solution = workspace.Workspace.Solution;
        var target = new PolicyTarget(solution, [.. solution.Projects.First(static project => project.Name is "Fixture.Trading").DocumentIds], workspace.Workspace.Root);

        var scan = await PolicyAnalyzers.IntroducedAsync(target, target, PolicySettings.Parse("""{"policy":{"groups":{"performance":"off"},"analyzers":{"CA1822":"warn"}}}"""), TimeSpan.Zero, TestContext.Current.CancellationToken);

        Assert.Empty(scan.Findings);
        Assert.EndsWith("analyzer id(s) not judged on this edit - they passed the 0 s budget; analyze reports them", Assert.Single(scan.Notes), StringComparison.Ordinal);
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
