using TerseSharp.Core;
namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class ToolSchemaSourceTests
{
    private const string Literals = """"
        using System.Threading;

        public sealed class LiteralTools
        {
            [McpServerTool(Name = "literal_tool")]
            [Description("abc" + "de")]
            public string Literal([Description("""xy""")] string? text = null, string[]? many = null, int count = 0, CancellationToken cancellationToken = default) => string.Empty;
        }
        """";

    private const string Constants = """
        using Token = System.Threading.CancellationToken;
        using CancellationToken = System.String;

        public sealed class ConstantTools
        {
            private const string Text = "abcd";

            [McpServerTool(Name = "constant_tool")]
            [Description(Text + "e")]
            public string Constant(Token stop, CancellationToken notAToken) => string.Empty;
        }
        """;

    private const string OwnConstants = """
        using System.Threading;

        public static class Texts { public const string Text = "far away"; }

        public sealed class OwnTools
        {
            private const string Lead = "ab", Text = (Lead + "cd");

            [McpServerTool(Name = "own_tool")]
            [Description(Text + Lead)]
            public string Own([Description(Text)] string text, CancellationToken cancellationToken) => string.Empty;
        }
        """;

    private const string OtherConstants = """
        public static class Texts { public const string Text = "far away"; }

        public sealed class OtherTools
        {
            [McpServerTool(Name = "other_tool")]
            [Description(Texts.Text)]
            public string Other() => string.Empty;
        }
        """;

    private const string GlobalAlias = """
        global using CancellationToken = System.String;

        public sealed class AliasedTools
        {
            [McpServerTool(Name = "alias_tool")]
            public string Aliased(CancellationToken text) => string.Empty;
        }
        """;

    private const string GlobalWord = """
        using System.Threading;

        public sealed class GlobalTools
        {
            [McpServerTool(Name = "global_tool")]
            public global::System.String Named(CancellationToken cancellationToken) => string.Empty;
        }
        """;

    private const string Budget = """
        namespace TerseSharp.Core;

        public static class ToolSurfaceBudget
        {
            public const int Advertised = 123;
            public const string NoteHeadroom = "x";
            public const int RunTestsHeadroom = 67;
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Literals, "literal_tool", 32, 3, false)]
    [InlineData(Constants, "constant_tool", 27, 1, true)]
    [InlineData(GlobalAlias, "alias_tool", 14, 1, true)]
    [InlineData(GlobalWord, "global_tool", 11, 0, false)]
    [InlineData(OwnConstants, "own_tool", 22, 1, false)]
    [InlineData(OtherConstants, "other_tool", 18, 0, true)]
    public async Task DeclaredAsync_OverAWorkspace_AnswersWhatReadingEveryFileAnswers(string source, string name, int basis, int parameters, bool isCompiled)
    {
        using var loaded = await OpenedAsync(source);

        var declared = await ToolSchemaSource.DeclaredAsync(loaded.Workspace, Token);

        Assert.Equal([new DeclaredTool(name, basis, parameters)], declared);
        Assert.Equal(isCompiled, loaded.Workspace.CompilationsRealized);
        Assert.Equal(await ToolSchemaSource.DeclaredAsync(loaded.Workspace.Solution, Token), declared);
    }

    [Theory]
    [InlineData(Budget, false)]
    [InlineData("// Headrooms\n" + Budget, false)]
    public async Task BudgetDeclaredAsync_ForLiteralConstants_CompilesNothing(string source, bool isCompiled)
    {
        using var loaded = await OpenedAsync(source);

        var budget = await ToolSurfaceBudget.DeclaredAsync(loaded.Workspace, Token);

        Assert.NotNull(budget);
        Assert.Equal(123, budget.Advertised);
        Assert.Equal([new SurfaceHeadroom("run_tests", 67)], budget.Headrooms);
        Assert.Equal(isCompiled, loaded.Workspace.CompilationsRealized);
    }

    [Fact]
    public async Task BudgetDeclaredAsync_ForAComputedConstant_AsksTheCompiler()
    {
        using var loaded = await OpenedAsync(Budget.Replace("67", "60 + 7", StringComparison.Ordinal));

        var budget = await ToolSurfaceBudget.DeclaredAsync(loaded.Workspace, Token);

        Assert.NotNull(budget);
        Assert.Equal([new SurfaceHeadroom("run_tests", 67)], budget.Headrooms);
    }

    [Fact]
    public async Task BudgetDeclaredAsync_ForTheSameNameInAnotherNamespace_IsNull()
    {
        using var loaded = await OpenedAsync(Budget.Replace("namespace TerseSharp.Core;", "namespace Fixture.Elsewhere;", StringComparison.Ordinal));

        Assert.Null(await ToolSurfaceBudget.DeclaredAsync(loaded.Workspace, Token));
    }

    [Fact]
    public async Task WorkingTreeSurface_AfterADescriptionChangedOnDisk_PricesTheNewOne()
    {
        using var loaded = await OpenedAsync(Literals);
        var path = Path.Combine(loaded.Files.ProjectDirectory, "Added.cs");

        loaded.Sync.Watching();

        var before = await WorkingTreeSurface.ReadAsync(loaded.Workspace, Token);

        Assert.Same(before, await WorkingTreeSurface.ReadAsync(loaded.Workspace, Token));

        await File.WriteAllTextAsync(path, Literals.Replace("\"de\"", "\"defg\"", StringComparison.Ordinal), Token);
        await loaded.SyncAsync(path, Token);

        Assert.Equal(34, Assert.Single((await WorkingTreeSurface.ReadAsync(loaded.Workspace, Token)).Tools).Basis);
    }

    private static async Task<TemporaryWorkspace> OpenedAsync(string source)
    {
        var loaded = await TemporaryWorkspace.OpenAsync(Token);

        await File.WriteAllTextAsync(Path.Combine(loaded.Files.ProjectDirectory, "Added.cs"), source, Token);
        await loaded.ReloadAsync(Token);

        return loaded;
    }
}
