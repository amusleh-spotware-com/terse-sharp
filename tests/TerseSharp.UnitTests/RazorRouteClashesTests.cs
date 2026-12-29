using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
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
    [InlineData("Orders", "Bills", true)]
    [InlineData("Widgets", "AdminPages", false)]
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

    [Theory]
    [InlineData("a.razor", "b.razor")]
    [InlineData("b.razor", "a.razor")]
    public void Judge_ForPagesReadInAnyOrder_NamesTheSamePageAsTheDuplicate(string first, string second)
    {
        using var workspace = new AdhocWorkspace();
        var solution = Applications(workspace.CurrentSolution);
        var shop = solution.Projects.First(static project => project.Name is "Shop");

        var found = Assert.Single(RazorRouteClashes.Judge([new("/", first, shop), new("/", second, shop)], solution));

        Assert.StartsWith("RZR006  b.razor:1  /  DUPLICATE_ROUTE  also declared by a.razor", found.Render(), StringComparison.Ordinal);
    }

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
        var pages = Add(ref solution, "AdminPages", []);
        var admin = Add(ref solution, "Admin", [shared, pages]);

        var orders = Add(ref solution, "Orders", []);
        var bills = Add(ref solution, "Bills", []);
        ProjectId[] runnable =
        [
            shop,
            admin,
            Add(ref solution, "Orchestrator", [shop, admin, widgets, pages], "Settings.json"),
            Add(ref solution, "Host", [orders, bills], "Settings.json"),
        ];

        Add(ref solution, "Pages.Tests", [shop, admin], "Probe.razor", TestFramework);

        return runnable.Aggregate(solution, static (known, id) => known.WithProjectCompilationOptions(id, new CSharpCompilationOptions(OutputKind.ConsoleApplication)));
    }

    private static ProjectId Add(ref Solution solution, string name, ProjectId[] references, string file = "Page.razor", string? framework = null)
    {
        var id = ProjectId.CreateNewId(name);

        solution = solution.AddProject(ProjectInfo
            .Create(id, VersionStamp.Default, name, name, LanguageNames.CSharp)
            .WithFilePath(name + ".csproj")
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .WithProjectReferences(references.Select(static reference => new ProjectReference(reference)))
            .WithMetadataReferences(framework is null ? [] : [MetadataReference.CreateFromFile(framework)])
            .WithAdditionalDocuments([DocumentInfo.Create(DocumentId.CreateNewId(id), file, filePath: name + "/" + file)]));

        return id;
    }
}
