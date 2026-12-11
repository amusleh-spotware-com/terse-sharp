using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RollbackHintsTests
{
    [Fact]
    public void CompileRegression_ForAFieldThisEditAddsWithNoWriter_NamesTheOneCallThatLandsBoth()
    {
        var error = Errors.CompileRegression(
            ["CS0649 src/OrderService.cs: Field 'Trading.OrderService.pending' is never assigned to"],
            new RollbackHints(Fields: ["Trading.OrderService.pending"]),
            "add_member");

        Assert.Contains("never assigned: Trading.OrderService.pending", error.Remedy, StringComparison.Ordinal);
        Assert.Contains("replace_symbol symbolId=", error.Remedy, StringComparison.Ordinal);
        Assert.Contains("add=[", error.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void CompileRegression_ForAFieldRejectedByAToolThatCannotBatchASymbolEdit_DoesNotNameReplaceSymbol()
    {
        var error = Errors.CompileRegression(
            ["CS0649 src/OrderService.cs: Field 'Trading.OrderService.pending' is never assigned to"],
            new RollbackHints(Fields: ["Trading.OrderService.pending"]),
            "write_text");

        Assert.Contains("never assigned: Trading.OrderService.pending", error.Remedy, StringComparison.Ordinal);
        Assert.DoesNotContain("replace_symbol", error.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void CompileRegression_WithNoHint_KeepsTheGenericRemedy()
    {
        var error = Errors.CompileRegression(["CS1002 src/A.cs: ; expected"], tool: "add_member");

        Assert.DoesNotContain("never assigned", error.Remedy, StringComparison.Ordinal);
        Assert.StartsWith("fix the edit", error.Remedy, StringComparison.Ordinal);
        Assert.DoesNotContain("allowErrors", error.Remedy, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("add_member", ", or pass allowErrors=true to land it before the member it names")]
    [InlineData("edit_text", ", or pass allowErrors=true beside the retryWith token below")]
    public void CompileRegression_WithNoHintAndANameNothingDeclaresYet_OffersTheOverride(string tool, string offer)
    {
        var error = Errors.CompileRegression(["CS0103 src/A.cs: The name 'Seed' does not exist in the current context", "CS1002 src/A.cs: ; expected"], tool: tool);

        Assert.Contains(offer, error.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void CompileRegression_ForAnUnimplementedInterfaceMember_NamesTheTypeSymbolIdsBatchThatKeepsTheTreeCompiling()
    {
        var error = Errors.CompileRegression(
            ["CS0535 src/A.cs: 'Handler' does not implement interface member"],
            new RollbackHints(Implementers: ["Trading.Handler", "Trading.Router"]),
            "add_member");

        Assert.Contains("add_member typeSymbolIds=[", error.Remedy, StringComparison.Ordinal);
        Assert.Contains("\"Trading.Handler\", \"Trading.Router\"", error.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void CompileRegression_WhenSeveralHintsAreSet_PrefersTheMoreSpecificOne()
    {
        var error = Errors.CompileRegression(
            ["CS0246 src/A.cs: the type or namespace name 'ImmutableArray' could not be found"],
            new RollbackHints(Imports: ["System.Collections.Immutable"], Fields: ["Trading.OrderService.pending"]),
            "add_member");

        Assert.Contains("usings=[\"System.Collections.Immutable\"]", error.Remedy, StringComparison.Ordinal);
        Assert.DoesNotContain("never assigned", error.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void CompileRegression_ForATypeNothingDeclaresAndNoImport_NamesTheWriteTextSequence()
    {
        var error = Errors.CompileRegression(["CS0246 src/OrderService.cs: The type or namespace name 'PendingProbe' could not be found"], tool: "add_member");

        Assert.Contains("a type a new file declares: write_text it first with force=true", error.Remedy, StringComparison.Ordinal);
        Assert.DoesNotContain("replace_symbol symbolIds/declarations batch", error.Remedy, StringComparison.Ordinal);
    }
}
