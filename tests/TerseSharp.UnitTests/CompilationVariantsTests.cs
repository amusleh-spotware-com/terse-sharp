using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class CompilationVariantsTests
{
    [Fact]
    public void Enabled_ForAnotherSetOfIds_KeepsOnlyTheLastCompilation()
    {
        var variants = new CompilationVariants();
        var compilation = CSharpCompilation.Create("Sample");
        var first = variants.Enabled(Wanted("CA1305"), compilation);

        Assert.Same(first, variants.Enabled(Wanted("CA1305"), compilation));
        Assert.NotSame(first, variants.Enabled(Wanted("CA1822"), compilation));
        Assert.NotSame(first, variants.Enabled(Wanted("CA1305"), compilation));
    }

    private static PolicyAnalyzerIds Wanted(string id) =>
        PolicyAnalyzerIds.From(PolicySettings.Parse("{\"policy\":{\"analyzers\":{\"" + id + "\":\"warn\"}}}"));
}
