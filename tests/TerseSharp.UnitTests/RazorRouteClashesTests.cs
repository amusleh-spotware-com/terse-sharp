using System.Globalization;
using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RazorRouteClashesTests
{
    private static readonly string TestFramework = typeof(FactAttribute).Assembly.Location;

    [Theory]
    [InlineData("Shop", "Shop", true)]
    [InlineData("Shop", "Shared", true)]
    [InlineData("Shared", "Admin", true)]
    [InlineData("Widgets", "Shared", true)]
    [InlineData("Shop", "Admin", false)]
    [InlineData("Widgets", "Admin", false)]
    public void Judge_ForOneRouteInTwoProjects_ReportsItOnlyWhereOneApplicationHoldsBoth(string first, string second, bool clash)
    {
        string[] expected = clash ? [Finding(1, 0)] : [];

        Assert.Equal(expected, Judged([first, second]));
    }

    [Fact]
    public void Judge_ForARouteTwoApplicationsShare_NamesTheEarlierPageOfTheSameApplication() =>
        Assert.Equal([Finding(2, 1), Finding(3, 0)], Judged(["Shop", "Admin", "Admin", "Widgets"]));

    [Fact]
    public void Judge_ForPagesOfNoProject_ReportsNothing()
    {
        using var workspace = new AdhocWorkspace();

        Assert.Empty(RazorRouteClashes.Judge([new("/", "0.razor", null), new("/", "1.razor", null)], workspace.CurrentSolution));
    }

    private static string Finding(int later, int earlier) => string.Create(
        CultureInfo.InvariantCulture,
        $"RZR006  {later}.razor:1  /  DUPLICATE_ROUTE  also declared by {earlier}.razor - AmbiguousMatchException on navigation");

    private static string[] Judged(string[] owners)
    {
        using var workspace = new AdhocWorkspace();
        var solution = Applications(workspace.CurrentSolution);
        var routes = owners.Index().Select(owner => new RazorRoute(
            "/",
            string.Create(CultureInfo.InvariantCulture, $"{owner.Index}.razor"),
            solution.Projects.First(project => string.Equals(project.Name, owner.Item, StringComparison.Ordinal))));

        return [.. RazorRouteClashes.Judge(routes, solution).Select(static finding => finding.Render())];
    }

    private static Solution Applications(Solution solution)
    {
        Add(ref solution, "Shared", []);

        var shared = Add(ref solution, "Shared", []);
        var widgets = Add(ref solution, "Widgets", []);
        var shop = Add(ref solution, "Shop", [shared, widgets]);
        var admin = Add(ref solution, "Admin", [shared]);

        Add(ref solution, "Orchestrator", [shop, admin], "Settings.json");
        Add(ref solution, "Pages.Tests", [shop, admin], "Probe.razor", TestFramework);

        return solution;
    }

    private static ProjectId Add(ref Solution solution, string name, ProjectId[] references, string file = "Page.razor", string? framework = null)
    {
        var id = ProjectId.CreateNewId(name);

        solution = solution.AddProject(ProjectInfo
            .Create(id, VersionStamp.Default, name, name, LanguageNames.CSharp)
            .WithFilePath(name + ".csproj")
            .WithProjectReferences(references.Select(static reference => new ProjectReference(reference)))
            .WithMetadataReferences(framework is null ? [] : [MetadataReference.CreateFromFile(framework)])
            .WithAdditionalDocuments([DocumentInfo.Create(DocumentId.CreateNewId(id), file, filePath: name + "/" + file)]));

        return id;
    }
}
