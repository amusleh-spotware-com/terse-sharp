using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RedirectedSitesTests
{
    private const string Source = "class Sample { int Step(int size) => size; int Run(int size) => Step(size); }";
    private const string Edited = "class Sample { int LongStep(int size, int pace) => size; int Run(int size) => LongStep(size, 2); }";

    [Fact]
    public async Task OfAsync_ForARenamedCallWithAnAddedArgument_PairsItWithItsMovedPosition()
    {
        using var workspace = new AdhocWorkspace();

        var sites = await EditedSites.OfAsync(Change(workspace), TestContext.Current.CancellationToken);

        Assert.Contains(sites, static site => site.Before == Source.LastIndexOf("(size)", StringComparison.Ordinal) && site.After == Edited.LastIndexOf("(size, 2)", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CheckedAsync_WhenAProjectDoesNotEvaluate_SaysTheOtherConfigurationWasNotChecked()
    {
        MsBuildBootstrap.Ensure();

        using var workspace = new AdhocWorkspace();
        var change = Change(workspace);
        var sites = await EditedSites.OfAsync(change, TestContext.Current.CancellationToken);

        var note = await RedirectedSites.CheckedAsync(default, change, sites, TestContext.Current.CancellationToken);

        Assert.StartsWith("NOTE the other configuration was not checked for the lines this edit changed: a project did not evaluate", note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditNoteAsync_WhenAProjectDoesNotEvaluate_NamesTheUnchangedLinesToo()
    {
        MsBuildBootstrap.Ensure();

        using var workspace = new AdhocWorkspace();

        var note = await RedirectedSites.EditNoteAsync(default, Change(workspace), "change_signature", TestContext.Current.CancellationToken);

        Assert.StartsWith("NOTE the other configuration was not checked for the lines this edit changed and the unchanged lines that name LongStep: a project did not evaluate", note, StringComparison.Ordinal);
    }

    private static SolutionChange Change(AdhocWorkspace workspace)
    {
        var project = workspace.CurrentSolution
            .AddProject("One", "One", LanguageNames.CSharp)
            .WithParseOptions(CSharpParseOptions.Default.WithPreprocessorSymbols("DEBUG"));
        var document = project.Solution
            .WithProjectFilePath(project.Id, Path.GetFullPath("NoSuchProject.csproj"))
            .GetProject(project.Id)!
            .AddDocument("Sample.cs", Source, filePath: Path.GetFullPath("Sample.cs"));
        var before = document.Project.Solution;

        return new(before, before.WithDocumentText(document.Id, SourceText.From(Edited)), [document.Id], Path.GetFullPath("."));
    }
}
