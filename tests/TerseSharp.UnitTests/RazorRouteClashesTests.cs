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
    public async Task Judge_ForOneRouteInTwoProjects_ReportsItOnlyWhereOneApplicationHoldsBoth(string first, string second, bool clash)
    {
        string[] expected = clash ? [Finding(1, 0)] : [];

        Assert.Equal(expected, await JudgedAsync([first, second]));
    }

    [Fact]
    public async Task Judge_ForARouteTwoApplicationsShare_NamesTheEarlierPageOfTheSameApplication() =>
        Assert.Equal([Finding(2, 1), Finding(3, 0)], await JudgedAsync(["Shop", "Admin", "Admin", "Widgets"]));

    [Theory]
    [InlineData("a.razor", "b.razor")]
    [InlineData("b.razor", "a.razor")]
    public async Task Judge_ForPagesReadInAnyOrder_NamesTheSamePageAsTheDuplicate(string first, string second)
    {
        using var workspace = new AdhocWorkspace();
        var solution = Applications(workspace.CurrentSolution);
        var shop = solution.Projects.First(static project => project.Name is "Shop");

        var found = Assert.Single(await RazorRouteClashes.JudgeAsync([new("/", first, shop), new("/", second, shop)], solution, TestContext.Current.CancellationToken));

        Assert.StartsWith("RZR006  b.razor:1  /  DUPLICATE_ROUTE  also declared by a.razor", found.Render(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Judge_ForPagesOfNoProject_ReportsNothing()
    {
        using var workspace = new AdhocWorkspace();

        Assert.Empty(await RazorRouteClashes.JudgeAsync([new("/", "0.razor", null), new("/", "1.razor", null)], workspace.CurrentSolution, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("<ProjectReference Include=\"Pages.csproj\" /><ProjectReference Include=\".\\Widgets.csproj\" />", true)]
    [InlineData("<ProjectReference Include=\"Pages.csproj; Widgets.csproj\" />", true)]
    [InlineData("<ProjectReference Include=\"Pages.csproj;Shop.csproj\" />", false)]
    [InlineData("<ProjectReference Include=\"Widgets.csproj\" Condition=\"false\" />", false)]
    [InlineData("<ProjectReference Include=\"Widgets.csproj\" ReferenceOutputAssembly=\"false\" />", false)]
    [InlineData("<ProjectReference Include=\"Widgets.csproj\"><ReferenceOutputAssembly>false</ReferenceOutputAssembly></ProjectReference>", false)]
    [InlineData("<ProjectReference Include=\"Pages.csproj;Widgets.csproj\"><ReferenceOutputAssembly>true</ReferenceOutputAssembly></ProjectReference>", true)]
    public async Task Judge_ForAHostThatAlsoStartsAnApplication_CountsTheLibrariesItsProjectFileNames(string references, bool clash)
    {
        var folder = Directory.CreateTempSubdirectory("terse-routes-").FullName;
        using var workspace = new AdhocWorkspace();
        var solution = Hosted(workspace.CurrentSolution, folder);
        string[] expected = clash ? ["RZR006  Widgets.razor:1  /  DUPLICATE_ROUTE  also declared by Pages.razor - AmbiguousMatchException on navigation"] : [];
        var routes = solution.Projects
            .Where(static owner => Path.GetFileName(owner.Name) is "Widgets" or "Pages")
            .Select(static owner => new RazorRoute("/", Path.GetFileName(owner.Name) + ".razor", owner));

        await File.WriteAllTextAsync(Path.Combine(folder, "Host.csproj"), "<Project><ItemGroup>" + references + "</ItemGroup></Project>", TestContext.Current.CancellationToken);

        var found = await RazorRouteClashes.JudgeAsync(routes, solution, TestContext.Current.CancellationToken);

        Directory.Delete(folder, recursive: true);
        Assert.Equal(expected, found.Select(static finding => finding.Render()));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("{id:int}", 0)]
    [InlineData("/orders", 1)]
    [InlineData("~/orders", 1)]
    public async Task Judge_ForTwoPagesOfOneProject_ReportsOnlyARouteThatDoesNotStartAtTheFile(string template, int expected)
    {
        using var workspace = new AdhocWorkspace();
        var solution = Applications(workspace.CurrentSolution);
        var shop = solution.Projects.First(static project => project.Name is "Shop");

        Assert.Equal(expected, (await RazorRouteClashes.JudgeAsync([new(template, "a.cshtml", shop), new(template, "b.cshtml", shop)], solution, TestContext.Current.CancellationToken)).Count);
    }

    private static string Finding(int later, int earlier) => string.Create(
        CultureInfo.InvariantCulture,
        $"RZR006  {later}.razor:1  /  DUPLICATE_ROUTE  also declared by {earlier}.razor - AmbiguousMatchException on navigation");

    private static async Task<string[]> JudgedAsync(string[] owners)
    {
        using var workspace = new AdhocWorkspace();
        var solution = Applications(workspace.CurrentSolution);
        var routes = owners.Index().Select(owner => new RazorRoute(
            "/",
            string.Create(CultureInfo.InvariantCulture, $"{owner.Index}.razor"),
            solution.Projects.First(project => string.Equals(project.Name, owner.Item, StringComparison.Ordinal))));

        return [.. (await RazorRouteClashes.JudgeAsync(routes, solution, TestContext.Current.CancellationToken)).Select(static finding => finding.Render())];
    }

    private static Solution Hosted(Solution solution, string folder)
    {
        var widgets = Add(ref solution, Path.Combine(folder, "Widgets"), []);
        var pages = Add(ref solution, Path.Combine(folder, "Pages"), []);
        var shop = Add(ref solution, Path.Combine(folder, "Shop"), [widgets]);
        var host = Add(ref solution, Path.Combine(folder, "Host"), [widgets, pages, shop], "Settings.json");

        return solution
            .WithProjectCompilationOptions(shop, new CSharpCompilationOptions(OutputKind.ConsoleApplication))
            .WithProjectCompilationOptions(host, new CSharpCompilationOptions(OutputKind.ConsoleApplication));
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
