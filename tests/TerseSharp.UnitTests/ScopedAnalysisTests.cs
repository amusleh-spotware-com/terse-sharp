using System.Globalization;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ScopedAnalysisTests
{
    private const string Flawed = """
        using System.Text;

        namespace Fixture.Trading;

        public class OrderService(IOrderRepository repository)
        {
            private int counted;

            public string Describe(int amount) => amount.ToString();

            public int Count() { counted = 2; return 1; }

            internal System.Collections.Generic.IList<int> Made() { var made = new System.Collections.Generic.List<int>(); return made; }

            public Order? Find(OrderId id) => repository.Find(id);
        }
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("unchanged")]
    [InlineData("edited")]
    [InlineData("settings")]
    [InlineData("dependency")]
    [InlineData("exe")]
    [InlineData("generated")]
    public async Task FindAsync_ForEachFile_AnswersWhatAWholePassAnswersThere(string change)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var project = Trading(loaded.Workspace.Solution);

        await FoundAsync(await ScopeAsync(project, "OrderService.cs"));

        var changed = Trading(Changed(project, change));
        var fresh = FileScope.Whole(changed, (await CompilationAsync(changed)).Clone());
        var whole = await FoundAsync(fresh);
        var reported = SuppressedDiagnostics.Reported(fresh, Token);

        foreach (var document in changed.Documents.Concat(await changed.GetSourceGeneratedDocumentsAsync(Token)))
        {
            var scope = await PathScopeAsync(changed, document.FilePath!);

            Assert.Equal(In(document, whole), In(document, await FoundAsync(scope)));
            Assert.Equal(In(document, reported), In(document, SuppressedDiagnostics.Reported(scope, Token)));
        }

        Assert.NotEmpty(whole);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InFilesAsync_ForAnIdASuppressorAnswers_LeavesNothingForACleanupToFix(bool isSuppressed)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var project = Trading(loaded.Workspace.Solution);
        var analyzer = new MethodAnalyzer(new(MethodSuppressor.Suppressed, "title", "message", "category", DiagnosticSeverity.Warning, isEnabledByDefault: true));
        AnalyzerImageReference reference = new(isSuppressed ? [analyzer, new MethodSuppressor()] : [analyzer]);
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { loaded.Document("OrderService.cs").FilePath! };

        var pending = await ProjectDiagnostics.InFilesAsync(Trading(project.Solution.WithProjectAnalyzerReferences(project.Id, [reference])), files, static id => id is MethodSuppressor.Suppressed, Token);

        Assert.Equal(isSuppressed, pending.IsEmpty);
    }

    [Fact]
    public async Task FindAsync_AfterTheSettingsOfOneRuleChange_ReportsItAtTheNewSeverity()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var project = Trading(loaded.Workspace.Solution.WithDocumentText(loaded.Document("OrderService.cs").Id, SourceText.From(Flawed)));
        var before = await FoundAsync(await ScopeAsync(project, "OrderService.cs"));
        var after = await FoundAsync(await ScopeAsync(Trading(Changed(project, "settings")), "OrderService.cs"));

        Assert.DoesNotContain(before, static diagnostic => diagnostic is { Id: "CA1305", Severity: DiagnosticSeverity.Error });
        Assert.Contains(after, static diagnostic => diagnostic is { Id: "CA1305", Severity: DiagnosticSeverity.Error });
    }

    [Fact]
    public async Task FindAsync_ForAnAnalyzerThatReportsIntoAnotherFile_FindsItInTheFileItNames()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var project = Trading(loaded.Workspace.Solution);
        var reporting = Trading(project.Solution.WithProjectAnalyzerReferences(project.Id, [new AnalyzerImageReference([new FarAnalyzer(new("TEST002", "title", "message", "category", DiagnosticSeverity.Warning, isEnabledByDefault: true))])]));

        Assert.Equal(["TEST002"], (await FoundAsync(await ScopeAsync(reporting, "OrderService.cs"))).Select(static diagnostic => diagnostic.Id));
        Assert.Empty(await FoundAsync(await ScopeAsync(reporting, "OrderSide.cs")));
    }

    [Theory]
    [InlineData("""{"policy":{"analyzers":{"CA1305":"warn"}}}""", DiagnosticSeverity.Info)]
    [InlineData("""{"policy":{"analyzers":{"CA1305":"reject"}}}""", DiagnosticSeverity.Warning)]
    public async Task ReportedAsync_ForAnIdThePolicyNames_FollowsThePolicyInForceAndNotTheOneAskedBefore(string policy, DiagnosticSeverity expected)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var scope = await ScopeAsync(Trading(loaded.Workspace.Solution.WithDocumentText(loaded.Document("OrderService.cs").Id, SourceText.From(Flawed))), "OrderService.cs");
        var analyzers = ProjectDiagnostics.Analyzers(scope.Project);

        await AskedAnalysis.ReportedAsync(scope, analyzers, PolicyAnalyzerIds.From(PolicySettings.Parse("""{"policy":{"analyzers":{"CA1305":"off"}}}""")), Token);

        var reported = await AskedAnalysis.ReportedAsync(scope, analyzers, PolicyAnalyzerIds.From(PolicySettings.Parse(policy)), Token);

        Assert.Equal(expected, Assert.Single(reported, static diagnostic => diagnostic.Id is "CA1305").Severity);
    }

    [Theory]
    [InlineData("public class Sample { private int unused; }")]
    [InlineData("public class Sample { private int assigned = 1; }")]
    [InlineData("public class Sample { private int written; public void Set() => written = 3; }")]
    [InlineData("public class Sample { private int unset; public int Get() => unset; }")]
    [InlineData("public class Sample { private event System.Action? Raised; }")]
    [InlineData("public class Sample { private int first; private int second; public void Set() => (first, second) = (1, 2); }")]
    [InlineData("public class Sample { private int named; public string Name() => nameof(named); }")]
    [InlineData("public class Sample { private int used; public int Next() { used = 4; return used; } }")]
    [InlineData("public class Sample { private readonly int[] items; public Sample() => items = [1]; public int First() => items[0]; }")]
    [InlineData("public class Sample { private System.DateTime at; public void Set() => at = default; public int Year() => at.Year; }")]
    [InlineData("public class Sample { private int counted; public void Add() => counted++; }")]
    [InlineData("public class Sample { private int counted; public void Add() { counted++; } public int All() => counted; }")]
    [InlineData("public class Sample { private int counted; public void Add() => System.Threading.Interlocked.Increment(ref counted); }")]
    [InlineData("public class Sample { private readonly int[] kept = new int[2]; public void Set() => kept[0] = 1; }")]
    [InlineData("public class Sample { private readonly int[] kept = new int[2]; public int Get() => kept[0]; }")]
    [InlineData("public struct Point { public int X; } public class Sample { private Point at; public void Set() => at.X = 1; }")]
    [InlineData("public struct Point { public int X; } public class Sample { private Point at; public int Get() => at.X; }")]
    [InlineData("internal class Sample { internal int Unset; public int Get() => Unset; }")]
    [InlineData("public class Sample { private int broken; public int Get() => missing; }")]
    [InlineData("using System.Text; public class Sample { public void Run() { int dead = 1; return; } }")]
    public async Task Reported_ForOneFile_AnswersWhatTheWholeCompilationReportsThere(string text)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var project = Trading(loaded.Workspace.Solution.WithDocumentText(loaded.Document("OrderSide.cs").Id, SourceText.From(text)));
        var document = project.Documents.First(static candidate => candidate.Name is "OrderSide.cs");
        var whole = SuppressedDiagnostics.Reported(FileScope.Whole(project, (await CompilationAsync(project)).Clone()), Token);
        var scope = await ScopeAsync(project, "OrderSide.cs");

        Assert.False(scope.IsWhole);
        Assert.Equal(In(document, whole), In(document, SuppressedDiagnostics.Reported(scope, Token)));
    }

    [Fact]
    public async Task FindAsync_ForPrivateMembersOfOneFile_NamesOnlyTheOnesNothingReferences()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var document = loaded.Document("OrderSide.cs");
        const string Text = "public class Sample { private int Called() => 1; private int Dead() => 2; private static int Grouped(int x) => x; private int Named() => 3; public object Run() => (Called(), new[] { 1 }.Select(Grouped), nameof(Named)); }";

        Assert.True(await loaded.Workspace.AdoptAsync(loaded.Workspace.Solution.WithDocumentText(document.Id, SourceText.From("using System.Linq;\n" + Text)), Token));

        var found = await DeadCodeService.FindAsync(loaded.Workspace, [Trading(loaded.Workspace.Solution)], DiagnosticScope.Of(loaded.Workspace.Root, [document.FilePath!]), Token);

        Assert.Contains("'Dead' is never referenced", Assert.Single(found, static finding => finding.StartsWith("TERSE001", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindAsync_ForTopLevelStatements_LooksAtTheTypeTheyDeclareToo()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var document = loaded.Document("OrderSide.cs");
        var project = Trading(loaded.Workspace.Solution.WithDocumentText(document.Id, SourceText.From("System.Console.WriteLine(1);\n\npartial class Program { private static int Dead() => 1; }\n")));
        var found = await DeadCodeService.FindAsync(loaded.Workspace, [project], DiagnosticScope.Of(loaded.Workspace.Root, [document.FilePath!]), Token);

        Assert.Equal(2, found.Count(static finding => finding.StartsWith("TERSE001", StringComparison.Ordinal) && (finding.Contains("'<Main>$'", StringComparison.Ordinal) || finding.Contains("'Dead'", StringComparison.Ordinal))));
    }

    private static Task<ImmutableArray<Diagnostic>> FoundAsync(FileScope scope) =>
        ScopedAnalysis.FindAsync(scope, ProjectDiagnostics.Analyzers(scope.Project), Token);

    private static async Task<FileScope> ScopeAsync(Project project, string name) => await FileScope.OfAsync(
        project,
        await CompilationAsync(project),
        project.Documents.Where(document => IsNamed(document, name)).Select(static document => document.FilePath!).ToHashSet(StringComparer.OrdinalIgnoreCase),
        Token);

    private static async Task<FileScope> PathScopeAsync(Project project, string path) =>
        await FileScope.OfAsync(project, await CompilationAsync(project), new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(path) }, Token);

    private static bool IsNamed(Document document, string name) => string.Equals(document.Name, name, StringComparison.Ordinal);

    private static async Task<Compilation> CompilationAsync(Project project) =>
        await project.GetCompilationAsync(Token) ?? throw new InvalidOperationException(project.Name + " has no compilation");

    private static Project Trading(Solution solution) => solution.Projects.First(static project => project.Name is "Fixture.Trading");

    private static Solution Changed(Project project, string change) => change switch
    {
        "edited" => WithText(project, "OrderService.cs", Flawed),
        "dependency" => WithText(project, "OrderSide.cs", "namespace Fixture.Trading; public enum OrderSide { Buy, Sell, Sell_Short } internal class Unsealed { public int Value() => 1; }"),
        "exe" => WithText(project.WithCompilationOptions(project.CompilationOptions!.WithOutputKind(OutputKind.ConsoleApplication)), "OrderSide.cs", "namespace Fixture.Trading; public enum OrderSide { Buy, Sell } internal class First { static async void Main() => await System.Threading.Tasks.Task.Yield(); } internal class Second { static void Main() { } static void Main(int count) { } }"),
        "generated" => project.AddAnalyzerReference(new Impact.GeneratorReference(new TextGenerator("namespace Fixture.Trading; internal class Made { private int unused; public int Value() => 1; }").AsSourceGenerator())).Solution,
        "settings" => project.Solution.AddAnalyzerConfigDocument(
            DocumentId.CreateNewId(project.Id),
            ".editorconfig",
            SourceText.From("[*.cs]\ndotnet_diagnostic.CA1305.severity = error\ndotnet_diagnostic.CA1822.severity = none\ndotnet_diagnostic.CA1852.severity = warning\n"),
            filePath: Path.Combine(Path.GetDirectoryName(project.FilePath)!, ".editorconfig")),
        _ => project.Solution,
    };

    private static Solution WithText(Project project, string name, string text) =>
        project.Solution.WithDocumentText(project.Documents.First(document => IsNamed(document, name)).Id, SourceText.From(text));

    private static string[] In(Document document, IEnumerable<Diagnostic> found) =>
        [.. found.Where(diagnostic => string.Equals(diagnostic.Location.SourceTree?.FilePath, document.FilePath, StringComparison.Ordinal)).Select(Described).Order(StringComparer.Ordinal)];

    private static string Described(Diagnostic diagnostic) =>
        diagnostic.Id + " " + diagnostic.Severity + " " + diagnostic.IsSuppressed + " " + diagnostic.Location.GetLineSpan() + " " + diagnostic.GetMessage(CultureInfo.InvariantCulture);
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("MicrosoftCodeAnalysisCorrectness", "RS1001", Justification = "A test double handed to AnalyzerImageReference as an instance; it is never discovered by its attribute.")]
internal sealed class FarAnalyzer(DiagnosticDescriptor descriptor) : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [descriptor];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSymbolAction(
            found =>
            {
                if (found.Symbol.Name is "OrderSide" && found.Compilation.GetTypeByMetadataName("Fixture.Trading.OrderService") is { } service)
                    found.ReportDiagnostic(Diagnostic.Create(descriptor, service.Locations[0]));
            },
            SymbolKind.NamedType);
    }
}
