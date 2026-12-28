using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class InactiveIndexTests
{
    [Theory]
    [InlineData("$\"text {Call(Inner.Value)} more\"")]
    [InlineData("$\"text {$\"deeper {Call(Inner.Value)}\"}\"")]
    [InlineData("$@\"text\n{Call(Inner.Value)}\"")]
    public void Names_InsideAnInterpolatedString_ListsTheCodeAndNeverTheText(string expression)
    {
        var source = "class A\n{\n#if OFF\n    string Off() => " + expression + ";\n#endif\n}\n";

        var names = InactiveIndex.Names(CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken));

        Assert.Equal(["Off", "Call", "Inner", "Value"], names.Select(static name => name.Name));
        Assert.All(names, name => Assert.Equal(name.Name, source.Substring(name.Position, name.Name.Length)));
    }

    [Fact]
    public void Names_ListsIdentifiersOfInactiveBranchesOnly_NeverCommentsOrStrings()
    {
        const string Source = "class A\n{\n#if OFF\n    // Commented\n    int Off() => Call(\"Quoted\");\n#if DEEPER\n    int Deeper;\n#endif\n#else\n    int On() => 1;\n#endif\n}\n";

        var names = InactiveIndex.Names(CSharpSyntaxTree.ParseText(Source, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken));

        Assert.Equal([("Off", 5), ("Call", 5), ("Deeper", 7)], names.Select(static name => (name.Name, name.Line)));
        Assert.All(names, name => Assert.Equal(name.Name, Source.Substring(name.Position, name.Name.Length)));
    }
}
