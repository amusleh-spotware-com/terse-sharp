using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class NamelessUsesTests
{
    [Fact]
    public void Inactive_ListsTheUsesOfHiddenBranchesAlone_WithTheirArgumentCounts()
    {
        const string Source = "class A\n{\n    int On() => list[1] + 2;\n#if OFF\n    int Off() => Make(new(3))[1, 2];\n#if DEEPER\n    A() : this(1) { total += -count; kept = none!; }\n#endif\n#else\n    int Other() => list[1];\n#endif\n}\n";

        var uses = NamelessUses.Inactive(Root(Source));

        Assert.Equal(
            [("new(...)", 1, 5), ("[...]", 2, 5), ("this(...)", 1, 7), ("+=", 2, 7), ("-", 1, 7)],
            uses.Select(static use => (use.Name, use.Arguments, use.Line)));
    }

    [Theory]
    [InlineData("public int this[int a, int b = 0] => a;", "[...]", 1, true)]
    [InlineData("public int this[int a, int b = 0] => a;", "[...]", 3, false)]
    [InlineData("public A(params int[] n) { }", "new(...)", 7, true)]
    [InlineData("public A(int n) { }", "base(...)", 1, true)]
    [InlineData("public A(int n) { }", "[...]", 1, false)]
    [InlineData("public static A operator +(A a, A b) => a;", "+=", 2, true)]
    [InlineData("public static A operator +(A a, A b) => a;", "+", 1, false)]
    [InlineData("public static bool operator <(A a, A b) => true;", "<=", 2, false)]
    [InlineData("public void operator +=(A a) { }", "+=", 2, true)]
    [InlineData("public static A operator &(A a, A b) => a;", "&&", 2, true)]
    [InlineData("public static A operator &(A a, A b) => a;", "||", 2, false)]
    public void Fits_ForAUse_ComparesTheSpellingAndTheArgumentCount(string declaration, string written, int arguments, bool fits)
    {
        var member = Root("class A { " + declaration + " }").DescendantNodes().OfType<MemberDeclarationSyntax>().ElementAt(1);

        Assert.Equal(fits, NamelessShape.Read(member)?.Fits(new InactiveName(written, 0, 1) { Arguments = arguments }));
    }

    [Fact]
    public void Described_ForMoreNamelessLinesThanTheCap_CountsThemInsteadOfListingThem()
    {
        NamedLine[] nameless = [.. Enumerable.Range(1, 6).Select(static line => new NamedLine("U.cs", line, "new(...)"))];

        Assert.Equal("6 line(s) may use it through new(...) here", NamedLines.Described(nameless, "here"));
        Assert.Equal("2 line(s) may use it through new(...) here: U.cs:1, U.cs:2", NamedLines.Described(nameless[..2], "here"));
        Assert.Equal("7 line(s) name W or may use it through new(...) here: W.cs:9, +6 more", NamedLines.Described([.. nameless, new("W.cs", 9, "W")], "here"));
    }

    private static SyntaxNode Root(string source) =>
        CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);
}
