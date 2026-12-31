using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DocumentLookupTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "terse-lookup");

    [Fact]
    public void Find_ForAFileSeveralProjectsCompile_AnswersTheFirstProjectOfTheSolution()
    {
        using var workspace = new AdhocWorkspace();
        var shared = Path.Combine(Root, "Shared.cs");
        var solution = workspace.CurrentSolution;

        for (var index = 0; index < 12; index++)
        {
            var project = ProjectId.CreateNewId();

            solution = solution
                .AddProject(project, "P" + index.ToString(System.Globalization.CultureInfo.InvariantCulture), "P", LanguageNames.CSharp)
                .AddDocument(DocumentId.CreateNewId(project), "Own.cs", SourceText.From(""), filePath: Path.Combine(Root, project.Id.ToString(), "Own.cs"));

            if (index > 1)
                solution = solution.AddDocument(DocumentId.CreateNewId(project), "Shared.cs", SourceText.From(""), filePath: shared);
        }

        Assert.Equal("P2", DocumentLookup.Find(solution, shared)?.Project.Name);
    }

    [Fact]
    public void Find_ForAnAdditionalFileOrOneNoProjectHolds_IsNull()
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Demo", LanguageNames.CSharp);
        var page = Path.Combine(Root, "Page.razor");
        var solution = project.Solution.AddAdditionalDocument(DocumentId.CreateNewId(project.Id), "Page.razor", "", filePath: page);

        Assert.Null(DocumentLookup.Find(solution, page));
        Assert.Null(DocumentLookup.Find(solution, Path.Combine(Root, "Absent.cs")));
    }

    [Fact]
    public void Find_ForADocumentWhosePathIsNotWrittenOut_StillFindsIt()
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Demo", LanguageNames.CSharp);
        var id = DocumentId.CreateNewId(project.Id);
        var solution = project.Solution.AddDocument(id, "Order.cs", SourceText.From(""), filePath: Path.Combine(Root, "src", "..", "Order.cs"));

        Assert.Equal(id, DocumentLookup.Find(solution, Path.Combine(Root, "Order.cs"))?.Id);
    }
}
