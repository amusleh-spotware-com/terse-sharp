using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class SourceWordIndexTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OfAsync_AfterADocumentIsEditedAddedOrRemoved_AnswersForTheSolutionItIsAskedAbout()
    {
        using var workspace = new AdhocWorkspace();
        using var index = new SourceWordIndex();
        var project = workspace.AddProject("Demo", LanguageNames.CSharp);
        var first = DocumentId.CreateNewId(project.Id);
        var second = DocumentId.CreateNewId(project.Id);
        var before = project.Solution.AddDocument(first, "A.cs", SourceText.From("class Alpha { }"));
        var edited = before.WithDocumentText(first, SourceText.From("class Beta { }"));
        var added = edited.AddDocument(second, "B.cs", SourceText.From("class Gamma { }"));

        Assert.Equal([first], await HoldingAsync(index, before, "Alpha"));
        Assert.Empty(await HoldingAsync(index, edited, "Alpha"));
        Assert.Equal([first], await HoldingAsync(index, edited, "Beta"));
        Assert.Equal([second], await HoldingAsync(index, added, "Gamma"));
        Assert.Empty(await HoldingAsync(index, added.RemoveDocument(second), "Gamma"));
        Assert.Equal([first], await HoldingAsync(index, before, "Alpha"));
        Assert.Empty(await HoldingAsync(index, added.RemoveProject(project.Id), "Beta"));
    }

    [Fact]
    public async Task OfAsync_WhenARebuildFails_ReadsTheMarkedFileAgainOnTheNextCall()
    {
        var path = Path.Combine(Path.GetTempPath(), "terse-words-" + Guid.NewGuid().ToString("N") + ".cs");
        using var workspace = new AdhocWorkspace();
        using var index = new SourceWordIndex();
        var project = workspace.AddProject("Demo", LanguageNames.CSharp);
        var marked = DocumentId.CreateNewId(project.Id);
        var solution = project.Solution.AddDocument(marked, "A.cs", new FileTextLoader(path, null)).WithDocumentFilePath(marked, path);
        var failing = solution.AddDocument(DocumentId.CreateNewId(project.Id), "B.cs", new FailingLoader());

        try
        {
            await File.WriteAllTextAsync(path, "class Before { }", Token);
            Assert.Equal([marked], await HoldingAsync(index, solution, "Before"));

            await File.WriteAllTextAsync(path, "class After { }", Token);
            index.Reread(path);
            await Assert.ThrowsAnyAsync<Exception>(() => HoldingAsync(index, failing, "After"));

            Assert.Equal([marked], await HoldingAsync(index, solution, "After"));
            Assert.Empty(await HoldingAsync(index, solution, "Before"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ReadAsync_AfterADocumentIsRemoved_ForgetsItsNames()
    {
        using var workspace = new AdhocWorkspace();
        var index = new GeneratedIndex();
        var project = workspace.AddProject("Demo", LanguageNames.CSharp);
        var second = DocumentId.CreateNewId(project.Id);
        var solution = project.Solution
            .AddDocument(DocumentId.CreateNewId(project.Id), "A.cs", SourceText.From("class Alpha { }"))
            .AddDocument(second, "B.cs", SourceText.From("class Beta { }"));

        await index.ReadAsync(solution, [], Token);

        foreach (var document in solution.Projects.Single().Documents)
            await index.Words.Written.OfAsync(document, Token);

        Assert.Equal(2, index.Words.Written.Count);

        await index.ReadAsync(solution.RemoveDocument(second), [], Token);

        Assert.Equal(1, index.Words.Written.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FindAsync_AfterAFileChangesOnDisk_FindsTheNewNameAndNeverTheOldOne(bool isReadFirst)
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var path = loaded.Files.OrderServicePath;

        Assert.NotEmpty((await SearchedAsync(loaded.Workspace, "OrderService")).Ranked);
        Assert.Empty((await SearchedAsync(loaded.Workspace, "RenamedOutside")).Ranked);

        await File.WriteAllTextAsync(path, (await File.ReadAllTextAsync(path, Token)).Replace("OrderService", "RenamedOutside", StringComparison.Ordinal), Token);

        if (isReadFirst)
            await loaded.Document(Path.GetFileName(path)).GetTextAsync(Token);

        await loaded.SyncAsync(path, Token);

        var found = (await SearchedAsync(loaded.Workspace, "RenamedOutside")).Ranked;

        Assert.Contains(found, static symbol => symbol.Name is "RenamedOutside");
        Assert.DoesNotContain((await SearchedAsync(loaded.Workspace, "OrderService")).Ranked, symbol => symbol.Locations.Any(location => PathBoundary.SameFile(location.GetLineSpan().Path, path)));
    }

    [Fact]
    public async Task FindAsync_AfterAFileIsAddedAndRemovedOnDisk_FindsItsNamesOnlyWhileItIsThere()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);
        var path = Path.Combine(Path.GetDirectoryName(loaded.Files.OrderServicePath)!, "Arrived.cs");

        Assert.Empty((await SearchedAsync(loaded.Workspace, "ArrivedOutside")).Ranked);

        await File.WriteAllTextAsync(path, "namespace Fixture.Trading; public sealed class ArrivedOutside { public OrderService? Service { get; } }", Token);
        Assert.True(await loaded.SyncAsync(path, Token));
        await loaded.ReloadAsync(Token);

        var arrived = Assert.Single((await SearchedAsync(loaded.Workspace, "ArrivedOutside")).Ranked);
        var service = (await SymbolLookup.ResolveAsync(loaded.Workspace, "OrderService", Token)).Value!;

        Assert.Equal("ArrivedOutside", arrived.Name);
        Assert.Contains("Arrived.cs", await UsagesAsync(loaded.Workspace, service), StringComparison.Ordinal);

        File.Delete(path);
        Assert.True(await loaded.SyncAsync(path, Token));
        await loaded.ReloadAsync(Token);

        Assert.Empty((await SearchedAsync(loaded.Workspace, "ArrivedOutside")).Ranked);
        Assert.DoesNotContain("Arrived.cs", await UsagesAsync(loaded.Workspace, (await SymbolLookup.ResolveAsync(loaded.Workspace, "OrderService", Token)).Value!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Prepare_RightAfterALoad_PublishesTheWordsTheFirstSearchReads()
    {
        using var loaded = await TemporaryWorkspace.OpenAsync(Token);

        loaded.Workspace.Prepare();
        await loaded.Workspace.Preparing;

        Assert.True((await loaded.Workspace.Indexes.Words.OfAsync(loaded.Workspace.Solution, Token)).Answers(loaded.Workspace.Solution));
        Assert.True(loaded.Workspace.Indexes.Words.Table.Find("OrderService") >= 0);
    }

    [Theory]
    [InlineData("class A { int \\u0042eta; }", true)]
    [InlineData("class A { string b = \"\\u2192 text\"; }", false)]
    [InlineData("class A { int Be\u200Bta; }", true)]
    [InlineData("/// <see cref=\"B&#101;ta\"/>\nclass A { }", true)]
    [InlineData("/// <see cref=\"B&#x65;ta\"/>\nclass A { }", true)]
    [InlineData("class A { string b = \"&#169; &#39; &# &lt;\"; }", false)]
    public void From_ForAnIdentifierTheScanCannotSpell_ServesTheFileForEveryName(string source, bool isOpaque)
    {
        var table = new WordTable();
        var words = FileWords.From(source, table, VersionStamp.Default);

        Assert.Equal(isOpaque, words.IsOpaque);
        Assert.Equal(isOpaque, words.MayHold(table.Named("Beta")));
    }

    [Theory]
    [InlineData("class A : I { void I.Run() { } }", "I.Run")]
    [InlineData("class A : N.I<int> { int N.I<int>.Count { get; } }", "N.I<int>.Count")]
    [InlineData("class A { void M() { return x.Run(); } }", null)]
    [InlineData("class A { void M() { await x.Run(); } }", null)]
    public void From_ForAnExplicitImplementation_KeepsItsQualifiedName(string source, string? name)
    {
        var table = new WordTable();
        var words = FileWords.From(source, table, VersionStamp.Default);

        Assert.Equal(name is not null, words.HasExplicitName);
        Assert.True(name is null || words.MayHold(table.Named(name)));
    }

    private static async Task<DocumentId[]> HoldingAsync(SourceWordIndex index, Solution solution, string word)
    {
        var words = await index.OfAsync(solution, Token);

        return [.. solution.ProjectIds.SelectMany(project => words.Holding(project, words.Table.Named(word)))];
    }

    private sealed class FailingLoader : TextLoader
    {
        public override Task<TextAndVersion> LoadTextAndVersionAsync(LoadTextOptions options, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("unreadable");
    }

    private static Task<string> UsagesAsync(LoadedWorkspace workspace, ISymbol symbol) =>
        ReferenceService.FindUsagesAsync(workspace, symbol, 100, containers: false, chosen: true, Token);

    private static Task<SymbolMatches> SearchedAsync(LoadedWorkspace workspace, string query) =>
        SymbolSearch.FindAsync(workspace, new SymbolSearchRequest(query, null, null, 50) { Indexed = true }, Token);
}
