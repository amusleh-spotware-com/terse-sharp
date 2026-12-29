using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyMovesTests
{
    private const string Blocking = """
        namespace Fixture.Trading;

        public sealed class Probe
        {
            public int Waits(System.Threading.Tasks.Task<int> task) => task.Result;
        }

        internal sealed class Unused
        {
            public int Blocks(System.Threading.Tasks.Task<int> task) => task.Result;
        }
        """;

    [Fact]
    public async Task RenameAsync_OfAMemberThatAlreadyBreaksARejectedRule_Lands()
    {
        using var workspace = await OpenAsync();
        var member = (await TypeAsync(workspace, "Fixture.Trading.Probe")).GetMembers("Waits").Single();

        AssertLandsClean(await RenameService.RenameAsync(workspace.Workspace, member, "Holds", Options("rename_symbol"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RenameAsync_OfATypeWhoseMemberAlreadyBreaksARejectedRule_Lands()
    {
        using var workspace = await OpenAsync();

        AssertLandsClean(await RenameService.RenameAsync(workspace.Workspace, await TypeAsync(workspace, "Fixture.Trading.Unused"), "Idle", Options("rename_symbol"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MoveTypeToFileAsync_OfATypeThatAlreadyBreaksARejectedRule_Lands()
    {
        using var workspace = await OpenAsync();

        AssertLandsClean(await RefactorService.MoveTypeToFileAsync(workspace.Workspace, await TypeAsync(workspace, "Fixture.Trading.Unused"), Options("move_type_to_file"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AddMemberAsync_WithTheSameFaultInANewMember_IsStillRefused()
    {
        using var workspace = await OpenAsync();

        var added = await SymbolEditService.AddMemberAsync(workspace.Workspace, await TypeAsync(workspace, "Fixture.Trading.Unused"), "public int Again(System.Threading.Tasks.Task<int> task) => task.Result;", Options("add_member"), TestContext.Current.CancellationToken);

        Assert.Equal(TerseErrorCode.PolicyViolation, added.Error?.Code);
    }

    [Theory]
    [InlineData("void Old() { }", "void New() { }", "Member 'New' is slow", 0)]
    [InlineData("void Old() { }", "void New() { }", "Member 'New' is loud", 1)]
    [InlineData("void Old() { }", "void Old() { } void New() { }", "Member 'New' is slow", 1)]
    [InlineData("void Old() { } void New() { }", "void New() { }", "Member 'New' is slow", 1)]
    public void Settled_ForAFaultOfARenamedMember_ForgivesOnlyTheRename(string before, string after, string measured, int expected) =>
        Assert.Equal(expected, Settled(before, after, Finding(PolicyRule.BlockingWait, "Old", "Member 'Old' is slow"), Finding(PolicyRule.BlockingWait, "New", measured)).Length);

    [Fact]
    public void Settled_ForARenameToAnotherBadName_ChargesTheName() =>
        Assert.Single(Settled("void ab() { }", "void cd() { }", Finding(PolicyRule.MethodNameLength, "ab", "method name 'ab' is 2 characters"), Finding(PolicyRule.MethodNameLength, "cd", "method name 'cd' is 2 characters")));

    [Fact]
    public void Introduced_ForAnotherShapeOfOneRuleInTheSameMember_ChargesIt()
    {
        var probe = new CodeRuleProbe(PolicyRule.ExceptionShape);
        var before = probe.Findings("class Sample { void Run() { try { Run(); } catch { } } }");
        var after = probe.Findings("class Sample { void Run() { throw new System.Exception(\"a\"); } }");

        Assert.Single(before);
        Assert.Single(after);
        Assert.Single(PolicyGate.Introduced(before, after));
    }

    [Fact]
    public void Introduced_ForTheSameShapeOverAnotherName_ChargesNothing()
    {
        var probe = new CodeRuleProbe(PolicyRule.BlockingWait);
        var before = probe.Findings("class Sample { int Run(System.Threading.Tasks.Task<int> first) => first.Result; }");
        var after = probe.Findings("class Sample { int Run(System.Threading.Tasks.Task<int> second) => second.Result; }");

        Assert.Single(after);
        Assert.Empty(PolicyGate.Introduced(before, after));
    }

    private static void AssertLandsClean(Result<string> result)
    {
        Assert.True(result.IsOk, result.Error?.Message);
        Assert.DoesNotContain("TERSE124", result.Value!, StringComparison.Ordinal);
    }

    private static PolicyFinding[] Settled(string before, string after, PolicyFinding held, PolicyFinding introduced) => PolicyMoves.Settled(
        new PolicySource("Probe.cs", "class Probe { " + before + " }", "class Probe { " + after + " }"),
        "Probe.cs",
        [held],
        [introduced],
        TestContext.Current.CancellationToken);

    private static PolicyFinding Finding(PolicyRule rule, string member, string measured) =>
        new(rule, PolicyAction.Reject, "Probe.cs", 1, 1, "Probe." + member, measured, "");

    private static EditOptions Options(string tool) => new(tool, DryRun: false, AllowErrors: false);

    private static async Task<INamedTypeSymbol> TypeAsync(TemporaryWorkspace workspace, string name)
    {
        var project = workspace.Workspace.Solution.Projects.First(static candidate => candidate.Name is "Fixture.Trading");
        var compilation = await project.GetCompilationAsync(TestContext.Current.CancellationToken);

        return compilation!.GetTypeByMetadataName(name)!;
    }

    private static async Task<TemporaryWorkspace> OpenAsync()
    {
        var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var folder = Path.GetDirectoryName(workspace.Files.OrderServicePath)!;

        await File.WriteAllTextAsync(Path.Combine(folder, "Probe.cs"), Blocking, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(workspace.Files.Root, TerseConfigFile.FileName), """{"policy":{"groups":{"async":"reject"}}}""", TestContext.Current.CancellationToken);
        PolicyCache.Forget();
        await workspace.ReloadAsync(TestContext.Current.CancellationToken);

        return workspace;
    }
}
