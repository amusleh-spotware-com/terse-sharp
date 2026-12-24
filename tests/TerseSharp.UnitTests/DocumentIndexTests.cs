using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class DocumentIndexTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FactsAsync_ForTenConcurrentQueries_WalksADocumentOnceUntilItsTextChanges()
    {
        using var workspace = new AdhocWorkspace();
        using var index = new DocumentIndex();
        var project = workspace.AddProject("Low", LanguageNames.CSharp);
        var document = workspace.AddDocument(project.Id, "Order.cs", SourceText.From("public sealed class Order;"));

        var answers = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => index.FactsAsync([document.Project], Token)));
        var first = answers[0][project.Id].Single();
        var edited = document.WithText(SourceText.From("public sealed class Quote;"));
        var second = (await index.FactsAsync([edited.Project], Token))[project.Id].Single();

        Assert.All(answers, facts => Assert.Same(first, facts[project.Id].Single()));
        Assert.NotSame(first, second);
        Assert.True(first.Declares(DeclaredNameMask.Pattern("Order")));
        Assert.False(second.Declares(DeclaredNameMask.Pattern("Order")));
        Assert.True(second.Declares(DeclaredNameMask.Pattern("Quote")));
    }

    [Theory]
    [InlineData("partial class C { [System.Text.RegularExpressions.GeneratedRegex(\"a\")] private static partial object Name(); }", true)]
    [InlineData("[JsonSerializableAttribute(typeof(int))] partial class C;", true)]
    [InlineData("global using Prompt = System.Text.RegularExpressions.GeneratedRegexAttribute;", true)]
    [InlineData("[System.Obsolete] class C { void Run() { } }", false)]
    public void From_ForAFrameworkGeneratorsAttributeOrAnAliasOfIt_SaysTheProjectGenerates(string source, bool prompted) =>
        Assert.Equal(prompted, DocumentFacts.From(CSharpSyntaxTree.ParseText(source, cancellationToken: Token).GetRoot(Token)).Prompted);

    [Fact]
    public async Task Generates_ForSdkProjectsWithoutATriggerAttribute_IsFalseAndTheirGeneratorsReallyEmitNothing()
    {
        using var registry = new WorkspaceRegistry();
        using var index = new DocumentIndex();
        await registry.LoadAsync(Path.Combine(Fixtures.RepositoryRoot, "fixtures", "SelectionSolution", "SelectionSolution.slnx"), Token);
        Project[] projects = [.. registry.All()[0].Solution.Projects];

        var facts = await index.FactsAsync(projects, Token);

        Assert.NotEmpty(projects);
        Assert.All(projects, project => Assert.Contains(project.AnalyzerReferences, reference => GeneratorPrompt.Awaited(project, reference)));
        Assert.All(projects, project => Assert.False(index.Generates(project, facts[project.Id])));

        foreach (var project in projects)
            Assert.Empty(await project.GetSourceGeneratedDocumentsAsync(Token));
    }
}
