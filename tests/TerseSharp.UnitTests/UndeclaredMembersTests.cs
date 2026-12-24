using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class UndeclaredMembersTests
{
    [Fact]
    public void Hint_MissingMemberErrorsOnly_NamesEachMemberOnItsType()
    {
        string[] errors =
        [
            "CS1061 src/A.cs: 'Fixture.Broken.Calculator' does not contain a definition for 'NotYetWritten' and no accessible extension method 'NotYetWritten' accepting a first argument of type 'Calculator' could be found",
            "CS0117 src/B.cs: 'Strings' does not contain a definition for 'Caption_New'",
        ];

        var hint = UndeclaredMembers.Hint(errors);

        Assert.NotNull(hint);
        Assert.Equal(["Calculator.NotYetWritten", "Strings.Caption_New"], hint);
    }

    [Fact]
    public void Hint_AnyOtherErrorBeside_NamesNothing() => Assert.Null(UndeclaredMembers.Hint(["CS0117 src/B.cs: 'Strings' does not contain a definition for 'X'", "CS0103 src/A.cs: The name 'y' does not exist in the current context"]));

    [Fact]
    public void Hint_AMemberOfAGenericType_NamesTheTypeWithoutItsArguments()
    {
        var hint = UndeclaredMembers.Hint(["CS1061 src/A.cs: 'List<Fixture.Trading.Order>' does not contain a definition for 'Totl' and no accessible extension method 'Totl' accepting a first argument of type 'List<Order>' could be found"]);

        Assert.NotNull(hint);
        Assert.Equal(["List.Totl"], hint);
    }

    [Fact]
    public void Hint_UndeclaredNamesOnly_NamesEachOnce()
    {
        var hint = UndeclaredMembers.Hint([
            "CS0103 src/A.cs: The name 'Seed' does not exist in the current context",
            "CS0103 src/B.cs: The name 'Doubled' does not exist in the current context",
            "CS0103 src/A.cs: The name 'Seed' does not exist in the current context",
        ]);

        Assert.NotNull(hint);
        Assert.Equal(["Doubled", "Seed"], hint);
    }

    [Theory]
    [InlineData("replace_symbol", "retry with the retryWith token below plus add=[\"<its declaration>\"]")]
    [InlineData("replace_symbol_body", "replace_symbol symbolId=\"<this member>\" declaration=\"<the whole member>\" add=[\"<its declaration>\"]")]
    [InlineData("add_member", "put its declaration in the same add_member call")]
    [InlineData("edit_text", "in the same edits=[...] batch")]
    [InlineData("write_text", "declare it in the content you send")]
    public void Remedy_ForANameNothingDeclares_NamesTheCallThatLandsBothForEachTool(string tool, string call)
    {
        var remedy = UndeclaredMembers.Remedy(["Doubled"], tool);

        Assert.StartsWith("the edit uses Doubled, which nothing in scope declares - a typo is fixed in the edit", remedy, StringComparison.Ordinal);
        Assert.Contains(call, remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void Remedy_ForANameRejectedByAToolWithNoRetryToken_NamesNoRetryWith() =>
        Assert.DoesNotContain("retryWith", UndeclaredMembers.Remedy(["Doubled"], "rename_symbol"), StringComparison.Ordinal);

    [Theory]
    [InlineData("edit_text")]
    [InlineData("write_text")]
    public void Remedy_ForAMemberOfAnExistingType_NamesTheAllowErrorsThenAddMemberSequence(string tool) =>
        Assert.Contains("retry with allowErrors=true beside the token first, then add_member it: its gate sees both", UndeclaredMembers.Remedy(["OrderService.NotYetDeclared"], tool), StringComparison.Ordinal);

    [Theory]
    [InlineData("add_member", "write_text it first with force=true")]
    [InlineData("replace_symbol_body", "write_text it first with force=true")]
    [InlineData("write_text", "send that file in the same files=[...] batch")]
    [InlineData("edit_text", "send that file in the same edits=[...] batch, as an entry with only path= and newText=")]
    public void TypeRemedy_ForATypeNothingDeclares_NamesTheCallThatLandsIt(string tool, string call)
    {
        var remedy = UnwrittenNames.TypeRemedy(["CS0246 src/A.cs: The type or namespace name 'PendingProbe' could not be found (are you missing a using directive or an assembly reference?)"], tool);

        Assert.NotNull(remedy);
        Assert.StartsWith("the edit uses PendingProbe, which nothing declares", remedy, StringComparison.Ordinal);
        Assert.Contains(call, remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void TypeRemedy_BesideAnyOtherErrorOrForAToolWithNoToken_NamesNothing()
    {
        Assert.Null(UnwrittenNames.TypeRemedy(["CS0246 src/A.cs: The type or namespace name 'PendingProbe' could not be found", "CS1002 src/A.cs: ; expected"], "add_member"));
        Assert.Null(UnwrittenNames.TypeRemedy(["CS0246 src/A.cs: The type or namespace name 'PendingProbe' could not be found"], "rename_symbol"));
    }
}
