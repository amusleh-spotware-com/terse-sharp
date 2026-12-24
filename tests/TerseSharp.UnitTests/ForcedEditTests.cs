using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ForcedEditTests : IDisposable
{
    private const string Declared = "public static class Adder { public static int Add(int left) => left; }";

    private readonly AdhocWorkspace workspace = new();

    [Fact]
    public async Task IntroducedAsync_WhenTheEditedProjectIsBrokenItself_NamesItsErrorsAndLeavesTheDependentsUncompiled()
    {
        var forced = await ForcedAsync("public static class Adder { public static int Sum(int left) => Missing(left); }");

        Assert.StartsWith("\nWARNING introduced errors=+1, landed by allowErrors=true\nCS0103 ", forced.Note, StringComparison.Ordinal);
        Assert.EndsWith("\n1 dependent project(s) not compiled - get_diagnostics lists their errors", forced.Note, StringComparison.Ordinal);
        Assert.Equal(1, forced.Uncompiled);
        Assert.Equal(1, forced.Timing.Scope.Projects);
    }

    [Fact]
    public async Task IntroducedAsync_WhenOnlyADependentBreaks_CompilesItAndNamesTheCaller()
    {
        var forced = await ForcedAsync("public static class Adder { public static int Sum(int left) => left; }");

        Assert.StartsWith("\nWARNING introduced errors=+1, landed by allowErrors=true\nCS0117 Caller.cs", forced.Note, StringComparison.Ordinal);
        Assert.DoesNotContain("not compiled", forced.Note, StringComparison.Ordinal);
        Assert.Equal(0, forced.Uncompiled);
        Assert.Equal(new GateScope(false, 2).Name, forced.Timing.Scope.Name);
        Assert.Equal(2, forced.Timing.Scope.Projects);
    }

    [Fact]
    public async Task IntroducedAsync_ForABodyEditThatCompiles_ChecksOneProjectAndNeverDiagnosesTheBaseline()
    {
        var forced = await ForcedAsync("public static class Adder { public static int Add(int left) => left + 1; }");

        Assert.Equal(string.Empty, forced.Note);
        Assert.Equal("project", forced.Timing.Scope.Name);
        Assert.Equal(TimeSpan.Zero, forced.Timing.Realize);
        Assert.True(forced.Timing.Compile > TimeSpan.Zero);
    }

    [Fact]
    public async Task IntroducedAsync_ForAGatedEdit_DiagnosesNothing() =>
        Assert.Equal(default, await ForcedAsync("public static class Adder { }", allowErrors: false));

    public void Dispose() => workspace.Dispose();

    private Task<ForcedDiagnosis> ForcedAsync(string edited, bool allowErrors = true)
    {
        var core = ProjectId.CreateNewId();
        var changed = DocumentId.CreateNewId(core);
        var caller = ProjectId.CreateNewId();
        var before = workspace.CurrentSolution
            .AddProject(Library(core, "Core"))
            .AddProject(Library(caller, "Caller"))
            .AddProjectReference(caller, new ProjectReference(core))
            .AddDocument(changed, "Adder.cs", Declared, filePath: Path.Combine(AppContext.BaseDirectory, "Adder.cs"))
            .AddDocument(DocumentId.CreateNewId(caller), "Caller.cs", "public static class Caller { public static int Twice() => Adder.Add(2); }", filePath: Path.Combine(AppContext.BaseDirectory, "Caller.cs"));

        return ForcedEdit.IntroducedAsync(
            new EditOptions("edit_text", DryRun: false, AllowErrors: allowErrors),
            new SolutionChange(before, before.WithDocumentText(changed, SourceText.From(edited)), [changed], AppContext.BaseDirectory),
            CompilationDiscard.Load,
            TestContext.Current.CancellationToken);
    }

    private static ProjectInfo Library(ProjectId id, string name) => ProjectInfo.Create(
        id,
        VersionStamp.Default,
        name,
        name,
        LanguageNames.CSharp,
        compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary),
        metadataReferences: [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]);
}
