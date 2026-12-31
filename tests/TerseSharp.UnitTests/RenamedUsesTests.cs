using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RenamedUsesTests
{
    [Theory]
    [InlineData("class C { int Go() => Api.Get(3); }", "class C { int Go() => Api.Fetch(3); }", false)]
    [InlineData("class C { int Go() => Api.Get(3); }", "class C { int Go() => Api.GetAll(3); }", false)]
    [InlineData("class C { int Go() => Api.Get<int>(3) + Api.Get<int>(4); }", "class C { int Go() => Api.Got<int>(3) + Api.Got<int>(4); }", false)]
    [InlineData("class C { int Get() => 3; }", "class C { int GetAll() => 3; }", true)]
    [InlineData("class C { int Get() => 3; int Go() => Get(); }", "class C { int GetAll() => 3; int Go() => GetAll(); }", true)]
    [InlineData("class C { string Go() => \"Get\"; }", "class C { string Go() => \"GetAll\"; }", true)]
    public async Task AnalyzedAsync_ForARename_KeepsTheFilesThatDeclareTheName(string source, string renamed, bool isAnalyzed)
    {
        using var workspace = new AdhocWorkspace();
        var before = workspace.AddProject("Renamed", LanguageNames.CSharp).AddDocument("C.cs", source).Project.Solution;
        var id = before.Projects.Single().DocumentIds.Single();
        var after = before.WithDocumentText(id, SourceText.From(renamed));
        var target = new PolicyTarget(before, [id], AppContext.BaseDirectory);

        var analyzed = await RenamedUses.AnalyzedAsync("rename_symbol", target, target with { Solution = after }, TestContext.Current.CancellationToken);

        Assert.Equal(isAnalyzed ? [id] : [], analyzed);
        Assert.Equal([id], await RenamedUses.AnalyzedAsync("edit_text", target, target with { Solution = after }, TestContext.Current.CancellationToken));
    }
}
