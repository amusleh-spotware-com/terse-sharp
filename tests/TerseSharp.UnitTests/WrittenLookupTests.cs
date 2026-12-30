using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class WrittenLookupTests
{
    private const int Window = 512;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("FixtureSolution", 200)]
    [InlineData("ConditionalSolution", 10)]
    [InlineData("MultiTargetSolution", 5)]
    [InlineData("RazorSolution", 10)]
    public async Task ResolveAsync_ForEveryNameTheSolutionDeclares_AnswersWhatTheUnindexedSearchAnswers(string fixture, int least)
    {
        using var registry = new WorkspaceRegistry();
        await registry.LoadAsync(Path.Combine(Fixtures.RepositoryRoot, "fixtures", fixture, fixture + ".slnx"), Token);
        var workspace = registry.All()[0];
        var declared = await DeclaredAsync(workspace.Solution, static _ => true);
        string[] asked = [.. declared.Where(symbol => symbol is not IPropertySymbol { IsIndexer: true } && symbol.Name.LastIndexOf('.') <= 0 && IsWritten(workspace.Solution, symbol)).SelectMany(Spellings).Distinct(StringComparer.Ordinal)];

        Assert.True(asked.Length >= least, asked.Length + " names");

        foreach (var text in asked)
            Assert.Equal((text, await ExpectedAsync(workspace.Solution, text)), (text, Answer(await SymbolLookup.ResolveAsync(workspace, text, Token))));
    }

    private static bool IsWritten(Solution solution, ISymbol symbol) =>
        symbol.Locations.Any(location => location.SourceTree is { } tree && !solution.GetDocumentIdsWithFilePath(tree.FilePath).IsEmpty);

    private static IEnumerable<string> Spellings(ISymbol symbol) => symbol is INamespaceSymbol
        ? []
        : [symbol.Name, SymbolReference.Simple(symbol), SymbolReference.Brief(symbol), symbol.ContainingNamespace.ToDisplayString() + "." + SymbolReference.Simple(symbol)];

    private static async Task<string> ExpectedAsync(Solution solution, string text)
    {
        if (SymbolReference.Parse(text) is not { } query)
            return "refused";

        ISymbol[] found = [.. (await DeclaredAsync(solution, name => string.Equals(name, query.Member, StringComparison.Ordinal)))
            .Where(symbol => SymbolReference.Matches(symbol, query))
            .DistinctBy(static symbol => SymbolId.From(symbol).Value, StringComparer.Ordinal)
            .DistinctBy(static symbol => symbol.ContainingAssembly?.Name + "/" + SymbolFormat.Location(symbol), StringComparer.Ordinal)];

        Assert.True(found.Length < Window);

        return found is [var only] ? SymbolId.From(only).Value : "refused";
    }

    private static string Answer(Result<ISymbol> resolved) => resolved is { IsOk: true, Value: { } symbol } ? SymbolId.From(symbol).Value : "refused";

    private static async Task<List<ISymbol>> DeclaredAsync(Solution solution, Func<string, bool> isWanted)
    {
        List<ISymbol> found = [];

        foreach (var project in solution.Projects)
            found.AddRange(await SymbolFinder.FindSourceDeclarationsAsync(project, isWanted, Token));

        return found;
    }
}
