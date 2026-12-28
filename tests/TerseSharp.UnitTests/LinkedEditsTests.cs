using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class LinkedEditsTests
{
    private static readonly SourceText Original = SourceText.From("alpha beta gamma");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Merged_ForEditsInDifferentPlaces_KeepsBoth() =>
        Assert.Equal("ALPHA beta GAMMA", LinkedEdits.Merged(Original, [[Change(0, 5, "ALPHA")], [Change(11, 5, "GAMMA")]]).ToString());

    [Fact]
    public void Merged_ForTheSameEditTwice_AppliesItOnce() =>
        Assert.Equal("alpha BETA! gamma", LinkedEdits.Merged(Original, [[Change(6, 4, "BETA"), Change(10, 0, "!")], [Change(6, 4, "BETA"), Change(10, 0, "!")]]).ToString());

    [Fact]
    public void Merged_ForEditsThatDisagreeAboutOnePlace_TakesTheFirstAndNeverMixesThem() =>
        Assert.Equal("alpha one gamma?", LinkedEdits.Merged(Original, [[Change(6, 4, "one")], [Change(7, 2, "two"), Change(16, 0, "?")]]).ToString());

    [Fact]
    public async Task AlignedAsync_WhenOneCompilationsCopyChanged_GivesEveryCopyThatTextAndListsThemAll()
    {
        using var workspace = new AdhocWorkspace();
        var (before, first, second) = Linked(workspace);
        var after = before.WithDocumentText(first, SourceText.From("class Renamed;"));

        var aligned = await LinkedEdits.AlignedAsync(before, after, [first], Token);

        Assert.Equal([first, second], aligned.Changed);
        Assert.Equal("class Renamed;", (await aligned.Solution.GetDocument(second)!.GetTextAsync(Token)).ToString());
    }

    [Fact]
    public async Task AlignedAsync_ForAFileNoOtherCompilationHolds_ReturnsTheEditAsItIs()
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.CurrentSolution.AddProject("One", "One", LanguageNames.CSharp);
        var document = project.AddDocument("Only.cs", "class Only;", filePath: Path.GetFullPath("Only.cs"));
        var before = document.Project.Solution;
        var after = before.WithDocumentText(document.Id, SourceText.From("class Changed;"));

        var aligned = await LinkedEdits.AlignedAsync(before, after, [document.Id], Token);

        Assert.Same(after, aligned.Solution);
        Assert.Equal([document.Id], aligned.Changed);
    }

    private static (Solution Solution, DocumentId First, DocumentId Second) Linked(AdhocWorkspace workspace)
    {
        var path = Path.GetFullPath("Shared.cs");
        var one = workspace.CurrentSolution.AddProject("One", "One", LanguageNames.CSharp).AddDocument("Shared.cs", "class Shared;", filePath: path);
        var two = one.Project.Solution.AddProject("Two", "Two", LanguageNames.CSharp).AddDocument("Shared.cs", "class Shared;", filePath: path);

        return (two.Project.Solution, one.Id, two.Id);
    }

    private static TextChange Change(int start, int length, string text) => new(new TextSpan(start, length), text);
}
