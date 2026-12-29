using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PolicyAnalyzerProjectTests
{
    private const string Id = "CA2012";

    private const string ByGroup = """{"policy":{}}""";

    private const string ByName = """{"policy":{"analyzers":{"CA2012":"warn"}}}""";

    [Theory]
    [InlineData(ByGroup, true, true, 0)]
    [InlineData(ByGroup, true, false, 0)]
    [InlineData(ByGroup, false, true, 0)]
    [InlineData(ByGroup, false, false, 0)]
    [InlineData(ByName, true, true, 1)]
    [InlineData(ByName, true, false, 1)]
    [InlineData(ByName, false, true, 1)]
    [InlineData(ByName, false, false, 1)]
    public async Task IntroducedAsync_ForAnIdTheProjectTurnsOff_JudgesItOnlyWhereThePolicyNamesIt(string policy, bool isEditorConfig, bool isOnByDefault, int expected)
    {
        var scan = await ScanAsync(policy, [new MethodAnalyzer(Described(isOnByDefault))], isEditorConfig ? WithEditorConfig : WithNoWarn);

        Assert.Equal(expected, scan.Findings.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task IntroducedAsync_ForAGroupIdTheProjectLeavesAlone_JudgesIt(bool isOnByDefault) =>
        Assert.Single((await ScanAsync(ByGroup, [new MethodAnalyzer(Described(isOnByDefault))], static (solution, _) => solution)).Findings);

    [Fact]
    public async Task IntroducedAsync_ForAnAnalyzerThatCannotSayWhatItReports_NamesItAndJudgesWithTheRest()
    {
        var scan = await ScanAsync(ByName, [new UnreadableAnalyzer(), new MethodAnalyzer(Described(isOnByDefault: true))], static (solution, _) => solution);

        Assert.Single(scan.Findings);
        Assert.Equal(["analyzer UnreadableAnalyzer failed with TypeInitializationException, so its ids were not judged"], scan.Notes);
    }

    [Fact]
    public async Task IntroducedAsync_ForAnAnalyzerThatCrashesAtWork_NamesItInsteadOfPassingTheEditSilently()
    {
        var scan = await ScanAsync("""{"policy":{"analyzers":{"CA2012":"reject"}}}""", [new CrashingAnalyzer(Described(isOnByDefault: true))], static (solution, _) => solution);

        Assert.Empty(scan.Findings);
        Assert.Equal(["analyzer CrashingAnalyzer failed with InvalidOperationException, so its ids were not judged"], scan.Notes);
    }

    private static DiagnosticDescriptor Described(bool isOnByDefault) => new(Id, "title", "message", "category", DiagnosticSeverity.Info, isOnByDefault);

    private static Solution WithEditorConfig(Solution solution, Project project) =>
        Configured(solution, project, "dotnet_diagnostic." + Id + ".severity = none");

    [Theory]
    [InlineData("dotnet_analyzer_diagnostic.severity = none", 0)]
    [InlineData("dotnet_analyzer_diagnostic.category-category.severity = none", 0)]
    [InlineData("dotnet_analyzer_diagnostic.severity = none\ndotnet_diagnostic.CA2012.severity = warning", 1)]
    [InlineData("dotnet_analyzer_diagnostic.category-Other.severity = none", 1)]
    public async Task IntroducedAsync_ForAGroupIdABulkSettingTurnsOff_JudgesItOnlyWhereItsOwnEntrySaysSo(string settings, int expected) =>
        Assert.Equal(expected, (await ScanAsync(ByGroup, [new MethodAnalyzer(Described(isOnByDefault: true))], (solution, project) => Configured(solution, project, settings))).Findings.Count);

    private static Solution Configured(Solution solution, Project project, string settings) => solution.AddAnalyzerConfigDocument(
        DocumentId.CreateNewId(project.Id),
        ".editorconfig",
        SourceText.From("root = true\n[*.cs]\n" + settings + "\n"),
        filePath: Path.Combine(Path.GetDirectoryName(project.FilePath)!, ".editorconfig"));

    private static Solution WithNoWarn(Solution solution, Project project) => solution.WithProjectCompilationOptions(
        project.Id,
        project.CompilationOptions!.WithSpecificDiagnosticOptions(project.CompilationOptions.SpecificDiagnosticOptions.SetItem(Id, ReportDiagnostic.Suppress)));

    private static async Task<PolicyScan> ScanAsync(string policy, ImmutableArray<DiagnosticAnalyzer> analyzers, Func<Solution, Project, Solution> shaped)
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var project = workspace.Workspace.Solution.Projects.First(static candidate => candidate.Name is "Fixture.Trading");
        var document = project.Documents.First(static candidate => candidate.Name is "OrderService.cs");
        var after = shaped(workspace.Workspace.Solution.WithProjectAnalyzerReferences(project.Id, [new AnalyzerImageReference(analyzers)]), project)
            .WithDocumentText(document.Id, SourceText.From("class Sample { void Run() { } }"));

        return await PolicyAnalyzers.IntroducedAsync(
            new PolicyTarget(after.WithDocumentText(document.Id, SourceText.From("")), [document.Id], workspace.Workspace.Root),
            new PolicyTarget(after, [document.Id], workspace.Workspace.Root),
            PolicySettings.Parse(policy),
            TimeSpan.FromMinutes(1),
            TestContext.Current.CancellationToken);
    }
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("MicrosoftCodeAnalysisCorrectness", "RS1001", Justification = "A test double handed to AnalyzerImageReference as an instance; it is never discovered by its attribute.")]
internal sealed class UnreadableAnalyzer : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => Read();

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
    }

    private static ImmutableArray<DiagnosticDescriptor> Read() => throw new TypeInitializationException(nameof(UnreadableAnalyzer), null);
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("MicrosoftCodeAnalysisCorrectness", "RS1001", Justification = "A test double handed to AnalyzerImageReference as an instance; it is never discovered by its attribute.")]
internal sealed class CrashingAnalyzer(DiagnosticDescriptor descriptor) : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [descriptor];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(static _ => throw new InvalidOperationException("the test needs a crash"), SyntaxKind.MethodDeclaration);
    }
}
