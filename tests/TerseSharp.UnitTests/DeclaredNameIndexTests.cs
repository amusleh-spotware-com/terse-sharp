using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DeclaredNameIndexTests
{
    private const string Trading = """
        namespace Fixture.Trading;
        public interface IHelpCenterWhatsNewItemsProvider { }
        public sealed class OrderService { public void Submit() { } }
        """;

    [Theory]
    [InlineData("IHelpCenterWhatsNewItemsProvider")]
    [InlineData("OSvc")]
    [InlineData("order service")]
    [InlineData("Fixture.Trading.OrderService")]
    [InlineData("Submit")]
    public void Declares_ANameThePatternMatcherAccepts_AdmitsTheFile(string query) =>
        Assert.True(Declares(Trading, query));

    [Theory]
    [InlineData("Quote")]
    [InlineData("Zebra")]
    public void Declares_APatternWithALetterNoDeclaredNameHolds_SkipsTheFile(string query) =>
        Assert.False(Declares(Trading, query));

    [Theory]
    [InlineData("public sealed record Order(decimal Quantity);", "EqualityContract")]
    [InlineData("public sealed record Order(decimal Quantity);", "Quantity")]
    [InlineData("public sealed class C : System.IDisposable { void System.IDisposable.Dispose() { } }", "IDisposableDispose")]
    [InlineData("public sealed class C { public static C operator +(C a, C b) => a; }", "Quote")]
    [InlineData("public sealed class Ünïcode { }", "Quote")]
    [InlineData("System.Console.WriteLine();", "Program")]
    [InlineData("public delegate void Handler();", "BeginInvoke")]
    [InlineData("public enum Side { Buy }", "value__")]
    public void Declares_ANameTheCompilerSynthesizesOrCannotFoldToAscii_AdmitsTheFile(string source, string query) =>
        Assert.True(Declares(source, query));

    [Fact]
    public void Declares_APatternWithANonAsciiLetter_AdmitsEveryFile() =>
        Assert.True(Declares(Trading, "Ünï"));

    private static bool Declares(string source, string query) => DeclaredNameIndex.Declares(
        CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken),
        query);
}
