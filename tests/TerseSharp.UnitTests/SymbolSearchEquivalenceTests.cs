using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class SymbolSearchEquivalenceTests
{
    private static readonly string[] Queries = ["e", "r", "Order", "order", "OSvc", "IOS", "Service", "Submit", "Trading", "Fixture", "Trading.OrderService", "OrderService.Submit", "get", "Id", "Test", "Missing", "System", "Dispose", "Item", "this", "a"];
    private static readonly string?[] Kinds = [null, "type", "method", "property", "field", "interface", "namespace", "class"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("FixtureSolution")]
    [InlineData("ConditionalSolution")]
    [InlineData("SelectionSolution")]
    [InlineData("RazorSolution")]
    [InlineData("MultiTargetSolution")]
    [InlineData("GeneratorSolution")]
    public async Task FindAsync_ForNarrowBroadAndFoldedQueries_AnswersWhatTheUnindexedSearchAnswers(string fixture)
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Path.Combine(Fixtures.RepositoryRoot, "fixtures", fixture, fixture + ".slnx"), Token);
        var workspace = registry.All()[0];
        var requests = Queries
            .SelectMany(static query => Kinds.Select(kind => new SymbolSearchRequest(query, kind, null, 1)))
            .SelectMany(static request => (SymbolSearchRequest[])[request, request with { FoldTests = true, Indexed = true }, request with { MaxResults = 50, FoldTests = true }, request with { Scope = "test", MaxResults = 20 }]);

        foreach (var request in requests)
            Assert.Equal(await UnindexedAsync(workspace.Solution, request), Answer(request, await SymbolSearch.FindAsync(workspace, request, Token)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("method")]
    public async Task FindAsync_ForAQueryPastTheCeiling_CountsEverySymbolAndRanksRoslynsFirstOnes(string? kind)
    {
        using var files = TemporarySolution.Create();
        await File.WriteAllTextAsync(Path.Combine(files.ProjectDirectory, "Many.cs"), Many(), Token);
        await File.WriteAllTextAsync(Path.Combine(files.ProjectDirectory, "Other.cs"), "using Part = System.Int64; namespace Fixture.Widgets; public partial class WidgetHolder { public void WidgetOf(Part part) { } public partial void WidgetPart(int two) { } }", Token);
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(files.SolutionPath, Token);
        var request = new SymbolSearchRequest("Widget", kind, null, 1);

        var matches = await SymbolSearch.FindAsync(registry.All()[0], request, Token);

        Assert.False(matches.TotalIsExact);
        Assert.Equal(await UnindexedAsync(registry.All()[0].Solution, request), Answer(request, matches));
    }

    private static string Many() => $$"""
        using Part = System.Int32;
        namespace Fixture.Widgets;
        public interface IWidget { void Widget(); int WidgetCount { get; } }
        public partial class WidgetHolder : IWidget
        {
            void IWidget.Widget() { }
            int IWidget.WidgetCount => 1;
            public void WidgetOf(Part part) { }
            public partial void WidgetPart(int one);
        {{string.Concat(Enumerable.Range(0, 300).Select(static number => $"    public void Widget{number}() {{ }} private int widget{number};\n"))}}
        }
        public sealed record WidgetLine(int WidgetSize) { public int WidgetSize { get; } = WidgetSize; }
        """;

    private static string Answer(SymbolSearchRequest request, SymbolMatches matches) =>
        $"{request.Query} {request.Kind} {request.Scope} {request.MaxResults} {request.FoldTests}: {matches.Total} exact={matches.TotalIsExact} withheld={matches.Withheld}\n{string.Join('\n', matches.Ranked.Select(static symbol => SymbolId.From(symbol).Value + " " + SymbolFormat.Location(symbol)))}";

    private static async Task<string> UnindexedAsync(Solution solution, SymbolSearchRequest request)
    {
        List<Found> found = [];

        foreach (var project in solution.Projects.Where(project => request.Scope is null || string.Equals(TestScope.Of(project), request.Scope, StringComparison.Ordinal)))
        {
            var declared = await SymbolFinder.FindSourceDeclarationsWithPatternAsync(project, request.Query, Token);

            found.AddRange(declared.Where(symbol => SymbolKindFilter.Matches(symbol, request.Kind)).Select(symbol => new Found(symbol, SymbolId.From(symbol).Value, TestScope.IsTest(project))));
        }

        var isExact = found.Count <= request.Ceiling;
        var window = found.Take(request.Ceiling).DistinctBy(static entry => entry.Id, StringComparer.Ordinal).ToArray();
        var kept = request.FoldsTests && isExact && window.Any(static entry => !entry.IsTest) ? [.. window.Where(static entry => !entry.IsTest)] : window;
        var ranked = kept
            .OrderBy(static entry => entry.IsTest)
            .ThenByDescending(static entry => entry.Symbol.DeclaredAccessibility is Accessibility.Public)
            .ThenBy(static entry => entry.Symbol.Name.Length)
            .ThenBy(static entry => entry.Id, StringComparer.Ordinal)
            .Take(ResultCap.Shown(kept.Length, request.MaxResults))
            .Select(static entry => entry.Symbol);

        return Answer(request, new SymbolMatches([.. ranked], kept.Length < window.Length || isExact ? kept.Length : found.Count, isExact, window.Length - kept.Length));
    }

    private readonly record struct Found(ISymbol Symbol, string Id, bool IsTest);
}
