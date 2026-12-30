using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PlainRoslynEquivalenceTests
{
    private const int Shards = 4;

    private static readonly string[] Metadata = ["M:System.IO.Stream.Flush", "T:System.IO.Stream", "M:System.IDisposable.Dispose"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EverySymbol_ByIdQualifiedAndShortName_ColdAndWarm_AnswersWhatPlainRoslynAnswers(bool isCold)
    {
        using var files = await LayeredSolution.WriteAsync(Token);
        using var plain = new WorkspaceRegistry(watch: false);
        await plain.LoadAsync(files.SolutionPath, Token);
        var truth = await Truth.OfAsync(plain.All()[0].Solution, Token);

        Assert.True(truth.Ids.Length > 100, truth.Ids.Length + " symbols");
        Assert.Contains("M:Infra.Late.Dispatch", truth.Ids);
        Assert.Contains("Controller.cs", await truth.AnswerAsync(new(Asking.Usages, "M:Infra.SqlStore.Save(System.Int32)"), Token), StringComparison.Ordinal);
        Assert.Contains("Hosts.cs", await truth.AnswerAsync(new(Asking.Usages, "T:Infra.SqlStore"), Token), StringComparison.Ordinal);

        var different = await Task.WhenAll(Enumerable.Range(0, Shards).Select(shard => Task.Run(() => DifferentAsync(files.SolutionPath, truth, new(shard, isCold)), Token)));

        string[] wrong = [.. different.SelectMany(static lines => lines)];

        Assert.True(wrong is [], wrong.Length + " different\n" + string.Join("\n\n", wrong.Take(5)));
    }

    [Fact]
    public async Task Replace_ForANameAGeneratorAlsoDeclares_IsRefusedAndLeavesTheHandWrittenMember()
    {
        using var files = await LayeredSolution.WriteAsync(Token);
        using var registry = new WorkspaceRegistry(watch: false);
        await registry.LoadAsync(files.SolutionPath, Token);
        var workspace = registry.All()[0];
        var written = await File.ReadAllTextAsync(files.Written("Other/Pages.cs"), Token);

        var replaced = await SymbolEditService.ReplaceDeclarationsAsync(workspace, ["Amount"], ["public int Amount => 2;"], new EditOptions("replace_symbol", DryRun: false, AllowErrors: false), Token);

        Assert.Equal(TerseErrorCode.AmbiguousSymbol, replaced.Error?.Code);
        Assert.Equal(written, await File.ReadAllTextAsync(files.Written("Other/Pages.cs"), Token));
    }

    private static async Task<List<string>> DifferentAsync(string solution, Truth truth, Part part)
    {
        using var registry = new WorkspaceRegistry(watch: false);
        await registry.LoadAsync(solution, Token);
        var workspace = registry.All()[0];
        List<string> different = [];

        foreach (var asked in truth.Asked.Where((_, index) => index % Shards == part.Shard))
        {
            if (part.IsCold)
                Assert.True(workspace.DropCompilations());

            var expected = await truth.AnswerAsync(asked, Token);
            var actual = await AnswerAsync(workspace, asked);

            if (!string.Equals(expected, actual, StringComparison.Ordinal))
                different.Add($"{asked}\n--- Roslyn\n{expected}\n--- TerseSharp\n{actual}");
        }

        return different;
    }

    private static async Task<string> AnswerAsync(LoadedWorkspace workspace, Question asked)
    {
        if (asked.Kind is Asking.Search)
            return PlainRoslyn.Listed((await SymbolSearch.FindAsync(workspace, new SymbolSearchRequest(asked.Text, null, null, 1000), Token)).Ranked);

        if (await SymbolLookup.ResolveAsync(workspace, asked.Text, Token) is not { IsOk: true, Value: { } symbol })
            return "refused";

        return asked.Kind switch
        {
            Asking.Usages => PlainRoslyn.Used(symbol, await NamedReferences.FindAsync(workspace.Indexes, workspace.Solution, symbol, Token)),
            Asking.Implementations => PlainRoslyn.Listed(await SymbolDerivation.FindAsync(workspace, symbol, Token)),
            _ => PlainRoslyn.Listed([symbol]),
        };
    }

    private readonly record struct Part(int Shard, bool IsCold);

    private enum Asking
    {
        Symbol,
        Usages,
        Implementations,
        Search,
    }

    private readonly record struct Question(Asking Kind, string Text);

    private sealed record Truth(Solution Solution, Compilation[] Compilations, ISymbol[] Declared, string[] Ids)
    {
        public IEnumerable<Question> Asked =>
        [
            .. Ids.Concat(Metadata).SelectMany(static id => (Question[])[new(Asking.Symbol, id), new(Asking.Usages, id), new(Asking.Implementations, id)]),
            .. Declared.Where(IsPlain).SelectMany(Names).Distinct(StringComparer.Ordinal).Select(static name => new Question(Asking.Symbol, name)),
            .. Declared.Select(static symbol => symbol.Name[(symbol.Name.LastIndexOf('.') + 1)..]).Distinct(StringComparer.Ordinal).Select(static name => new Question(Asking.Search, name)),
        ];

        public static async Task<Truth> OfAsync(Solution solution, CancellationToken cancellationToken)
        {
            Compilation[] compilations = [.. (await Task.WhenAll(solution.Projects.Select(project => project.GetCompilationAsync(cancellationToken)))).OfType<Compilation>()];
            ISymbol[] declared = [.. compilations.SelectMany(PlainRoslyn.Declared)];

            return new(solution, compilations, declared, [.. declared.Select(static symbol => SymbolId.From(symbol).Value).Distinct(StringComparer.Ordinal)]);
        }

        public async Task<string> AnswerAsync(Question asked, CancellationToken cancellationToken)
        {
            if (asked.Kind is Asking.Search)
                return PlainRoslyn.Listed((await Task.WhenAll(Solution.Projects.Select(project => PlainRoslyn.SearchedAsync(project, asked.Text, cancellationToken)))).SelectMany(static found => found).DistinctBy(static found => SymbolId.From(found).Value));

            if (Found(asked.Text) is not { } symbol)
                return "refused";

            return asked.Kind switch
            {
                Asking.Usages => await PlainRoslyn.UsedAsync(Solution, symbol, cancellationToken),
                Asking.Implementations => PlainRoslyn.Listed((await LinkedAsync(symbol, cancellationToken)).DistinctBy(static found => SymbolId.From(found).Value + SymbolFormat.Location(found))),
                _ => PlainRoslyn.Listed([symbol]),
            };
        }

        private async Task<ISymbol[]> LinkedAsync(ISymbol symbol, CancellationToken cancellationToken)
        {
            List<ISymbol> found = [];

            foreach (var linked in await LinkedSymbols.FindAsync(Solution, symbol, cancellationToken))
                found.AddRange(await SymbolDerivation.FindAsync(Solution, linked, cancellationToken));

            return [.. found];
        }

        private ISymbol? Found(string text)
        {
            var found = SymbolReference.IsDocumentationId(text) ? Compilations.SelectMany(compilation => DocumentationCommentId.GetSymbolsForDeclarationId(text, compilation)) : ByName(text);
            ISymbol[] places = [.. found.DistinctBy(static symbol => symbol.ContainingAssembly?.Name + "/" + SymbolFormat.Location(symbol), StringComparer.Ordinal)];

            return places is [var only] ? only : null;
        }

        private ISymbol[] ByName(string text) => SymbolReference.Parse(text) is { } query
            ? Array.FindAll(Declared, symbol => string.Equals(symbol.Name, query.Member, StringComparison.Ordinal) && SymbolReference.Matches(symbol, query))
            : [];

        private static bool IsPlain(ISymbol symbol) =>
            !symbol.Name.Contains('.', StringComparison.Ordinal) && symbol is not (IPropertySymbol { IsIndexer: true } or IMethodSymbol { MethodKind: not MethodKind.Ordinary });

        private static string[] Names(ISymbol symbol) =>
            [symbol.Name, SymbolReference.Simple(symbol), SymbolReference.Brief(symbol), symbol.ContainingNamespace.ToDisplayString() + "." + SymbolReference.Simple(symbol)];
    }
}
