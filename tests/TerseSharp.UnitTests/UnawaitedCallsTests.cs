using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UnawaitedCallsTests
{
    private const string Library = """
        using System.Collections.Generic;
        using System.Threading.Tasks;

        namespace Lib;

        public static class Guarded
        {
            public static async Task HandleAsync(this Task task) => await task;

            public static async Task<int> CountAsync(this Task task)
            {
                await task;
                return 1;
            }

            public static Task PassAsync(this Task task) => task;

            public static async IAsyncEnumerable<int> ManyAsync(this Task task)
            {
                await task;
                yield return 1;
            }
        }
        """;

    private static readonly MetadataReference Runtime = MetadataReference.CreateFromFile(typeof(object).Assembly.Location);

    [Theory]
    [InlineData("static void Drops(Task task) => task.HandleAsync();", 0)]
    [InlineData("static void Drops(Task task) { task.HandleAsync(); }", 0)]
    [InlineData("static void Drops(Task task) { task.CountAsync(); }", 0)]
    [InlineData("static int Drops { get { Task.CompletedTask.HandleAsync(); return 1; } }", 0)]
    [InlineData("static async Task Drops(Task task) { task.ManyAsync(); await task; }", 0)]
    [InlineData("static async Task Drops(Task task) { lock (task) { task.HandleAsync(); } await task; }", 0)]
    [InlineData("static void Drops(Task task) { lock (task) { Func<Task> drop = async () => { task.HandleAsync(); await task; }; drop.Invoke(); } }", 1)]
    [InlineData("static void Drops(Task task) { Guarded.HandleAsync(task.PassAsync()); }", 0)]
    [InlineData("static void Drops(Task task) { Action drop = () => task.HandleAsync(); drop(); }", 0)]
    [InlineData("static async Task Drops(Task task) { Action drop = () => task.HandleAsync(); drop(); await task; }", 0)]
    [InlineData("static async Task Drops(Task task) { task.HandleAsync(); await task; }", 1)]
    [InlineData("static async Task Drops(Task task) { task.PassAsync(); await task; }", 1)]
    [InlineData("static void Drops(Task task) { Func<Task> drop = async () => { task.HandleAsync(); await task; }; drop.Invoke(); }", 1)]
    [InlineData("static void Drops(Task task) { OwnAsync(task); } static async Task OwnAsync(Task task) => await task;", 1)]
    [InlineData("static void Drops(Task task) { task.HandleAsync(); OwnAsync(task); } static async Task OwnAsync(Task task) => await task;", 1)]
    public Task CompilerAsync_ForADroppedCall_ReportsWhatABuildAgainstTheCompiledLibraryReports(string members, int expected) =>
        MatchesTheBuildAsync($"internal static class Caller\n{{\n    {members}\n}}\n", OutputKind.DynamicallyLinkedLibrary, [], expected);

    [Theory]
    [InlineData("Task.CompletedTask.HandleAsync();", 1)]
    [InlineData("Task.CompletedTask.HandleAsync(); await Task.CompletedTask;", 1)]
    [InlineData("lock (new object()) { Task.CompletedTask.HandleAsync(); }", 0)]
    [InlineData("Action drop = () => Task.CompletedTask.HandleAsync(); drop();", 0)]
    public Task CompilerAsync_ForADroppedCallInTopLevelStatements_ReportsWhatTheBuildReports(string statements, int expected) =>
        MatchesTheBuildAsync(statements, OutputKind.ConsoleApplication, [], expected);

    [Fact]
    public Task CompilerAsync_WhenAnAnalyzerSuppressesAnotherWarning_StillReportsWhatTheBuildReports() =>
        MatchesTheBuildAsync(
            "internal static class Caller { static void Drops(Task task) { int unused; task.HandleAsync(); } }",
            OutputKind.DynamicallyLinkedLibrary,
            [new AnalyzerImageReference([new UnusedVariableSuppressor()])],
            expected: 0);

    private static async Task MatchesTheBuildAsync(string source, OutputKind kind, AnalyzerReference[] analyzers, int expected)
    {
        using var workspace = new AdhocWorkspace();
        var project = Referencing(workspace, source, kind).WithAnalyzerReferences(analyzers);
        var compilation = (await project.GetCompilationAsync(TestContext.Current.CancellationToken))!;

        var reported = await SuppressedDiagnostics.CompilerAsync(project, compilation, TestContext.Current.CancellationToken);

        Assert.Empty(reported.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error));
        Assert.Equal(expected, Unawaited(reported).Length);
        Assert.Equal(await BuiltAsync(project, compilation), Unawaited(reported));
    }

    private static Project Referencing(AdhocWorkspace workspace, string source, OutputKind kind)
    {
        var library = Added(workspace, "Lib", Library, OutputKind.DynamicallyLinkedLibrary);
        var caller = Added(workspace, "App", $"using System;\nusing System.Threading.Tasks;\nusing Lib;\n\n{source}", kind);
        var solution = caller.Solution.AddProjectReference(caller.Id, new ProjectReference(library.Id));

        return solution.GetProject(caller.Id)!;
    }

    private static Project Added(AdhocWorkspace workspace, string name, string source, OutputKind kind)
    {
        var project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            name,
            name,
            LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(kind),
            metadataReferences: [Runtime]));

        workspace.AddDocument(project.Id, $"{name}.cs", Microsoft.CodeAnalysis.Text.SourceText.From(source));

        return workspace.CurrentSolution.GetProject(project.Id)!;
    }

    private static async Task<string[]> BuiltAsync(Project project, Compilation compilation)
    {
        var library = await project.Solution.GetProject(project.ProjectReferences.Single().ProjectId)!.GetCompilationAsync(TestContext.Current.CancellationToken);
        using var image = new MemoryStream();
        Assert.True(library!.Emit(image, cancellationToken: TestContext.Current.CancellationToken).Success);
        var built = compilation.WithReferences(Runtime, MetadataReference.CreateFromImage(image.ToArray()));

        return Unawaited(built.GetDiagnostics(TestContext.Current.CancellationToken));
    }

    private static string[] Unawaited(IEnumerable<Diagnostic> diagnostics) =>
        [.. diagnostics.Where(static diagnostic => diagnostic.Id is "CS4014").Select(static diagnostic => diagnostic.Location.SourceSpan.ToString()).Order(StringComparer.Ordinal)];
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("MicrosoftCodeAnalysisCorrectness", "RS1001", Justification = "A test double handed to AnalyzerImageReference as an instance; it is never discovered by its attribute.")]
internal sealed class UnusedVariableSuppressor : DiagnosticSuppressor
{
    private static readonly SuppressionDescriptor Descriptor = new("TEST0001", "CS0168", "the test needs a suppressor that applies");

    public override ImmutableArray<SuppressionDescriptor> SupportedSuppressions => [Descriptor];

    public override void ReportSuppressions(SuppressionAnalysisContext context)
    {
        foreach (var diagnostic in context.ReportedDiagnostics)
            context.ReportSuppression(Suppression.Create(Descriptor, diagnostic));
    }
}
