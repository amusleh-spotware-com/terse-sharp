using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class UnityProjectTests
{
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task Findings_ForACoalesceUnityAnalyzersReport_AreLeftToThem(bool hasAnalyzers, int expected)
    {
        AnalyzerReference[] analyzers = hasAnalyzers ? [new AnalyzerImageReference([new MethodAnalyzer(Described("UNT0007"))])] : [];

        var found = await FindingsAsync("public class Tank : MonoBehaviour { Camera Pick(Camera first, Camera second) => first ?? second; }", new CSharpParseOptions(LanguageVersion.CSharp9), analyzers);

        Assert.Equal(expected, found.Length);
    }

    [Theory]
    [InlineData("UNITY_6000_4_OR_NEWER", 1)]
    [InlineData("UNITY_6000_5_OR_NEWER", 0)]
    public async Task Findings_ForASerializedDictionary_FollowTheEditorVersion(string symbol, int expected)
    {
        var parse = new CSharpParseOptions(LanguageVersion.CSharp9, preprocessorSymbols: [symbol]);

        var found = await FindingsAsync("public class Tank : MonoBehaviour { [SerializeField] System.Collections.Generic.Dictionary<string, int> scores; }", parse, []);

        Assert.Equal(expected, found.Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IntroducedAsync_WithASuppressorOfAWantedId_LeavesOutWhatItSuppresses(bool isSuppressed)
    {
        using var workspace = await TemporaryWorkspace.OpenAsync(TestContext.Current.CancellationToken);
        var project = workspace.Workspace.Solution.Projects.First(static candidate => candidate.Name is "Fixture.Trading");
        var document = project.Documents.First(static candidate => candidate.Name is "OrderService.cs");
        ImmutableArray<DiagnosticAnalyzer> analyzers = isSuppressed ? [new MethodAnalyzer(Described(MethodSuppressor.Suppressed)), new MethodSuppressor()] : [new MethodAnalyzer(Described(MethodSuppressor.Suppressed))];
        var after = workspace.Workspace.Solution.WithProjectAnalyzerReferences(project.Id, [new AnalyzerImageReference(analyzers)]);
        var before = after.WithDocumentText(document.Id, SourceText.From(""));

        var scan = await PolicyAnalyzers.IntroducedAsync(
            new PolicyTarget(before, [document.Id], workspace.Workspace.Root),
            new PolicyTarget(after, [document.Id], workspace.Workspace.Root),
            PolicySettings.Parse("""{"policy":{"analyzers":{"TEST0002":"warn"}}}"""),
            TimeSpan.FromMinutes(1),
            TestContext.Current.CancellationToken);

        Assert.Equal(isSuppressed, !scan.Findings.Any(static finding => finding.Id is MethodSuppressor.Suppressed));
    }

    private static DiagnosticDescriptor Described(string id) => new(id, "title", "message", "category", DiagnosticSeverity.Warning, isEnabledByDefault: true);

    private static async Task<PolicyFinding[]> FindingsAsync(string type, CSharpParseOptions parse, AnalyzerReference[] analyzers)
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            "Game",
            "Game",
            LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
            parseOptions: parse,
            metadataReferences: new CodeRuleProbe(PolicyRule.Unity).References,
            analyzerReferences: analyzers));

        foreach (var stub in UnityStubs.Files)
            workspace.AddDocument(project.Id, "Stub.cs", SourceText.From(stub));

        var document = workspace.AddDocument(project.Id, "Tank.cs", SourceText.From("using UnityEngine; " + type));
        var model = (await document.GetSemanticModelAsync(TestContext.Current.CancellationToken))!;
        var context = new RuleContext(PolicySettings.Parse("""{"policy":{}}"""), model) { Path = "Tank.cs", Project = document.Project, Compilations = [model.Compilation] };
        var root = await model.SyntaxTree.GetRootAsync(TestContext.Current.CancellationToken);

        return [.. CodeRuleScan.Findings(root, context, null).Where(static finding => finding.Rule is PolicyRule.Unity)];
    }
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("MicrosoftCodeAnalysisCorrectness", "RS1001", Justification = "A test double handed to AnalyzerImageReference as an instance; it is never discovered by its attribute.")]
internal sealed class MethodAnalyzer(DiagnosticDescriptor descriptor) : DiagnosticAnalyzer
{
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [descriptor];

    public override void Initialize(AnalysisContext context)
    {
        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.RegisterSyntaxNodeAction(Report, SyntaxKind.MethodDeclaration);
    }

    private void Report(SyntaxNodeAnalysisContext context) =>
        context.ReportDiagnostic(Diagnostic.Create(descriptor, ((MethodDeclarationSyntax)context.Node).Identifier.GetLocation()));
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("MicrosoftCodeAnalysisCorrectness", "RS1001", Justification = "A test double handed to AnalyzerImageReference as an instance; it is never discovered by its attribute.")]
internal sealed class MethodSuppressor : DiagnosticSuppressor
{
    public const string Suppressed = "TEST0002";

    private static readonly SuppressionDescriptor Descriptor = new("TEST0003", Suppressed, "the test needs a suppressor of an analyzer id");

    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions => [Descriptor];

    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (var diagnostic in context.ReportedDiagnostics)
            context.ReportSuppression(Suppression.Create(Descriptor, diagnostic));
    }
}
