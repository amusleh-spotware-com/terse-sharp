using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class AlteredNamesTests
{
    [Theory]
    [InlineData("class A { int Run() => 1; }", "class A { int Run() => 2; }", "")]
    [InlineData("class A { int Run() => 1; }", "class A { int Run() => 1; int More() => 2; }", "")]
    [InlineData("class A { int Run(int count) => 1; }", "class A { int  Run( int count ) => 1; }", "")]
    [InlineData("class A { int Run(int left, int right) => 1; }", "class A { int Run(int right, int left) => 1; }", "Run")]
    [InlineData("class A { string Name; } class B { string Name; }", "class A { string Label; } class B { string Name; }", "Name")]
    [InlineData("record A(int X);", "record A(int Y);", "X")]
    [InlineData("class A<T> { int Run() => 1; }", "class A { int Run() => 1; }", "A")]
    [InlineData("class A { int Run() => 1; }", "class A { class A { int Run() => 1; } }", "Run")]
    [InlineData("class A { int Run() => 1; }", "class A { int Go() => 1; }", "Run")]
    [InlineData("class A { int Run() => 1; }", "class A { int Run(int count) => 1; }", "Run")]
    [InlineData("class A { int Run() => 1; }", "class A { long Run() => 1; }", "Run")]
    [InlineData("class A { int first, second; }", "class A { int first; }", "second")]
    [InlineData("class A { A(int x) { } }", "class A { A(long x) { } }", "A")]
    [InlineData("record A(int X);", "record A(int X, int Y);", "A")]
    [InlineData("namespace One; class A { int Run() => 1; }", "namespace Two; class A { int Run() => 1; }", "A")]
    [InlineData("class A { int Run() => 1; }", "class B { int Run() => 1; }", "A")]
    [InlineData("partial class A { int Run() => 1; }", "class B;", "A,Run")]
    [InlineData("enum E { One, Two }", "enum E { One }", "Two")]
    public void Between_NamesOnlyTheDeclarationsACallerCanSeeChange(string before, string after, string expected) =>
        Assert.Equal(expected, string.Join(',', AlteredNames.Between([Root(before)], [Root(after)]).Select(static altered => altered.Name)));

    [Fact]
    public void Between_ForATypeMovedToAnotherFile_NamesNothing() =>
        Assert.Empty(AlteredNames.Between([Root("class A { int Run() => 1; } class B;"), Root("class C;")], [Root("class B;"), Root("class C; class A { int Run() => 1; }")]));

    [Theory]
    [InlineData("class A { int Run() => 1; }", true)]
    [InlineData("class A { private int Run() => 1; }", true)]
    [InlineData("partial class A { int Run() => 1; }", false)]
    [InlineData("class A { public int Run() => 1; }", false)]
    [InlineData("class A { private protected int Run() => 1; }", false)]
    [InlineData("interface A { int Run(); }", false)]
    public void Between_ConfinesAMemberToItsFileOnlyWhenNoOtherFileCanNameIt(string before, bool confined) =>
        Assert.Equal(confined, Assert.Single(AlteredNames.Between([Root(before)], [Root(before.Replace("Run", "Go", StringComparison.Ordinal))])).Confined);

    private static SyntaxNode Root(string source) => CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);
}
