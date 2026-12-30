using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RoslynIndexTests
{
    [Fact]
    public void NamePattern_WithTheRoslynThisServerShips_StillReachesItsMatcher() => Assert.True(
        NamePattern.IsKnown,
        "This Roslyn moved PatternMatcher, so every name search took the slow path of SymbolFinder: point the constants and accessors of NamePattern at the new members");

    [Fact]
    public async Task FillAsync_WithTheRoslynThisServerShips_ReadsEveryDocument()
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Demo", LanguageNames.CSharp);
        var document = workspace.AddDocument(project.Id, "A.cs", SourceText.From("class A : System.Exception { }"));

        await RoslynIndex.Bases.FillAsync([document.Project], TestContext.Current.CancellationToken);
        await RoslynIndex.Aliases.FillAsync([document.Project], TestContext.Current.CancellationToken);

        Assert.True(RoslynIndex.Bases.IsKnown);
        Assert.True(RoslynIndex.Aliases.IsKnown);
        Assert.True(document.TryGetSyntaxRoot(out _));
    }
}
