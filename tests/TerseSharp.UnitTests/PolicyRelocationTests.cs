using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class PolicyRelocationTests
{
    private const string AsyncRejected = """{"policy":{"groups":{"async":"reject"}}}""";

    private const string ObsoleteRejected = """{"policy":{"bans":{"presets":{"obsolete":"reject"}}}}""";

    private const string HealthRejected = """{"policy":{"rules":{"codeHealth":{"limit":10,"action":"reject"}}}}""";

    private const string Source = """
        namespace Fixture.Trading;

        public sealed class Probe
        {
            public int Waits(System.Threading.Tasks.Task<int> task) => task.Result;

            public int Waits(int count) => count;

            public void Opens()
            {
                using var task = OpenAsync();
            }

            private static System.Threading.Tasks.Task<System.IO.Stream> OpenAsync() => System.Threading.Tasks.Task.FromResult(System.IO.Stream.Null);
        }

        internal sealed class Unused
        {
            public int Blocks(System.Threading.Tasks.Task<int> task) => task.Result;
        }

        internal sealed class Crowded
        {
            public int Sum(int a, int b, int c, int d, int e, int f, int g) => a + b + c + d + e + f + g;

            public int Product(int a, int b, int c, int d, int e, int f, int g) => a * b * c * d * e * f * g;
        }

        public class Api
        {
            [System.Obsolete("use the other one")]
            public void Old() { }
        }

        public class Caller
        {
            public void Run(Api api) => api.Old();
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(AsyncRejected, "Fixture.Trading.Probe", "Waits", "Holds")]
    [InlineData(AsyncRejected, "Fixture.Trading.Unused", "", "Idle")]
    [InlineData(ObsoleteRejected, "Fixture.Trading.Api", "Old", "Legacy")]
    [InlineData(ObsoleteRejected, "Fixture.Trading.Api", "", "RetiredApi")]
    [InlineData(HealthRejected, "Fixture.Trading.Crowded", "", "Crammed")]
    public async Task RenameAsync_OfASymbolThatAlreadyBreaksARejectedRule_Lands(string policy, string type, string member, string newName)
    {
        using var workspace = await OpenAsync(policy);
        var owner = await TypeAsync(workspace, type);
        var symbol = owner.GetMembers(member).FirstOrDefault() ?? owner;

        AssertLandsClean(await RenameService.RenameAsync(workspace.Workspace, symbol, newName, Options("rename_symbol"), Token));
    }

    [Fact]
    public async Task RenameAsync_OfALocalWhoseNameIsAWordOfTheMessage_Lands()
    {
        using var workspace = await OpenAsync(AsyncRejected);
        var document = workspace.Workspace.Solution.Projects.Single().Documents.Single(static candidate => candidate.Name is "Probe.cs");
        var local = (await document.GetSyntaxRootAsync(Token))!.DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(static candidate => candidate.Identifier.ValueText is "task");

        AssertLandsClean(await RenameService.RenameAsync(workspace.Workspace, (await document.GetSemanticModelAsync(Token))!.GetDeclaredSymbol(local, Token)!, "file", Options("rename_symbol"), Token));
    }

    [Theory]
    [InlineData(AsyncRejected, "Fixture.Trading.Unused")]
    [InlineData(HealthRejected, "Fixture.Trading.Crowded")]
    public async Task MoveTypeToFileAsync_OfATypeThatAlreadyBreaksARejectedRule_Lands(string policy, string type)
    {
        using var workspace = await OpenAsync(policy);

        AssertLandsClean(await RefactorService.MoveTypeToFileAsync(workspace.Workspace, await TypeAsync(workspace, type), Options("move_type_to_file"), Token));
    }

    [Fact]
    public async Task AddMemberAsync_WithTheSameFaultInANewMember_IsStillRefused()
    {
        using var workspace = await OpenAsync(AsyncRejected);

        var added = await SymbolEditService.AddMemberAsync(workspace.Workspace, await TypeAsync(workspace, "Fixture.Trading.Unused"), "public int Again(System.Threading.Tasks.Task<int> task) => task.Result;", Options("add_member"), Token);

        Assert.Equal(TerseErrorCode.PolicyViolation, added.Error?.Code);
    }

    [Fact]
    public async Task ReplaceDeclarationAsync_ThatSwapsAFaultyMemberForAnotherFaultyOne_IsStillRefused()
    {
        using var workspace = await OpenAsync(AsyncRejected);
        var member = (await TypeAsync(workspace, "Fixture.Trading.Unused")).GetMembers("Blocks").Single();

        var replaced = await SymbolEditService.ReplaceDeclarationAsync(workspace.Workspace, member, "public int Other(System.Threading.Tasks.Task<int> work) => work.Result;", Options("replace_symbol") with { Rename = true }, Token);

        Assert.Equal(TerseErrorCode.PolicyViolation, replaced.Error?.Code);
    }

    [Fact]
    public void Charged_ForARenameToAnotherBadName_NamesIt() =>
        Assert.Equal(
            ["method name 'cd' is 2 characters"],
            PolicyRelocation.Charged([Short("ab"), Short("ef")], [Short("cd"), Short("ef")]).Select(static finding => finding.Measured));

    [Fact]
    public void Charged_ForARenameToABadNameAnotherMemberAlreadyHas_NamesTheSecondOne() =>
        Assert.Single(PolicyRelocation.Charged([Short("cd")], [Short("cd"), Short("cd") with { Declaration = "Other.cd" }]));

    [Fact]
    public void Charged_WhereAWarnedUseBecomesARejectedOne_NamesTheRejectedOne() =>
        Assert.Equal(PolicyAction.Reject, Assert.Single(PolicyRelocation.Charged([Banned(PolicyAction.Warn, "N:Legacy")], [Banned(PolicyAction.Reject, "N:Blocked")])).Action);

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
        Assert.DoesNotContain("policy  TERSE", result.Value!, StringComparison.Ordinal);
    }

    private static PolicyFinding Short(string name) =>
        new(PolicyRule.MethodNameLength, PolicyAction.Reject, "Probe.cs", 1, 1, "Probe." + name, "method name '" + name + "' is 2 characters", "");

    private static PolicyFinding Banned(PolicyAction action, string shape) =>
        new(PolicyRule.BannedApis, action, "Caller.cs", 1, 1, "Caller.Run", "uses " + shape, "") { Shape = shape };

    private static EditOptions Options(string tool) => new(tool, DryRun: false, AllowErrors: false);

    private static async Task<INamedTypeSymbol> TypeAsync(TemporaryWorkspace workspace, string name)
    {
        var compilation = await workspace.Workspace.Solution.Projects.Single().GetCompilationAsync(Token);

        return compilation!.GetTypeByMetadataName(name)!;
    }

    private static async Task<TemporaryWorkspace> OpenAsync(string policy)
    {
        var workspace = await TemporaryWorkspace.OpenAsync(Token);

        await File.WriteAllTextAsync(Path.Combine(workspace.Files.ProjectDirectory, "Probe.cs"), Source, Token);
        await File.WriteAllTextAsync(Path.Combine(workspace.Files.Root, TerseConfigFile.FileName), policy, Token);
        PolicyCache.Forget();
        await workspace.ReloadAsync(Token);

        var probe = workspace.Workspace.Solution.GetDocumentIdsWithFilePath(Path.Combine(workspace.Files.ProjectDirectory, "Probe.cs"));
        Assert.Contains((await PolicyGate.ScanAsync(workspace.Workspace, [.. probe], Token)).Findings, static finding => finding.Action is PolicyAction.Reject);

        return workspace;
    }
}
