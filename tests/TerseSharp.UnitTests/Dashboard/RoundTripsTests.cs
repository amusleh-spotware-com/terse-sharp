using System.Text.Json;
using TerseSharp.Core;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class RoundTripsTests
{
    [Theory]
    [InlineData("add_member", """{"typeSymbolIds":["A","B"],"declarations":["int x;","int y;"]}""", 1)]
    [InlineData("delete_symbol", """{"symbolId":"A","symbolIds":["B"," A ",""]}""", 1)]
    [InlineData("edit_text", """{"path":"a.md","edits":[{"oldText":"a","newText":"b"},{"oldText":"a","newText":"b"},{"oldText":"c","newText":"d"}]}""", 2)]
    [InlineData("write_text", """{"files":[{"path":"a","content":""},{"path":"b","content":""},{"path":"a","content":"x"}]}""", 1)]
    [InlineData("resx_set", """{"path":"a.resx","entries":"One=1\n\nTwo=2\nThree=3"}""", 0)]
    [InlineData("resx_set", """{"files":[{"path":"a.resx","entries":"One=1\nTwo=2"},{"path":"b.resx","entries":"One=1"},{"path":"c.resx"}]}""", 2)]
    [InlineData("run_tests", """{"tests":["A","B","C","D"],"projects":["X","Y","Z"]}""", 2)]
    [InlineData("build", """{"projects":["X","Y"],"properties":["A=1","B=2","C=3"]}""", 1)]
    [InlineData("build", """{"projects":["1","2","3","4","5","6","7","8","9","10","11","12"]}""", 9)]
    [InlineData("build", """{"projects":"X"}""", 0)]
    [InlineData("search_text", """{"queries":["a","b","c"],"paths":["src/**","tests/**"]}""", 0)]
    [InlineData("find_files", """{"globs":["*.cs","*.md"]}""", 0)]
    [InlineData("find_usages", """{"symbolIds":["A","B"]}""", 0)]
    [InlineData("unknown", """{"paths":["a","b"]}""", 0)]
    public void Avoided_IsTheTargetsABuiltInTakesOneByOne_LessTheCallItself(string tool, string arguments, int expected) =>
        Assert.Equal(expected, RoundTrips.Avoided(tool, Parsed(arguments), "done"));

    [Theory]
    [InlineData("read_text", """{"paths":["a.md","b.md"]}""", "2 files\na.md\n1: x\nb.md\n1: x", 0)]
    [InlineData("edit_text", """{"edits":[{"path":"a.md"},{"path":"b.md"},{"path":"c.md"}]}""", "a.md  changedLines=1\nb.md  changedLines=1\nREFUSED c.md: InvalidArgument - x", 1)]
    [InlineData("edit_text", """{"path":"a.md","edits":[{},{},{},{}]}""", "a.md  changedLines=2\nFAILED edit 2  InvalidArgument: oldText matched 0 times\n  remedy: x\nFAILED edit 4  InvalidArgument: oldText matched 0 times", 1)]
    [InlineData("edit_text", """{"path":"gone.md","edits":[{"path":"a.md"},{"path":"gone.md"},{},{"oldText":"x"}]}""", "a.md  changedLines=1  edits=1/1\nREFUSED gone.md: DocumentNotFound - x", 0)]
    [InlineData("edit_text", """{"edits":[{"path":"a.md"},{"path":"a.md"},{"path":"a.md"},{"path":"gone.md"},{"path":"gone.md"}]}""", "a.md  changedLines=1  edits=3/3\nREFUSED gone.md: DocumentNotFound - x", 2)]
    [InlineData("build", """{"projects":["A","B","C"]}""", "2/3 projects\nA\nbuild ok\nB\nERROR ProjectNotFound: no B\nC\nbuild ok", 1)]
    public void Avoided_CountsOnlyWhatTheAnswerHolds(string tool, string arguments, string answer, int expected) =>
        Assert.Equal(expected, RoundTrips.Avoided(tool, Parsed(arguments), answer));

    [Theory]
    [InlineData("edit_text", "{}", 2)]
    [InlineData("edit_text", """{"edits":[{},{"oldText":"z"},{}]}""", 2)]
    [InlineData("edit_text", """{"edits":[{"path":"new.md","newText":"x"}]}""", 3)]
    [InlineData("write_text", """{"files":[{"path":"b.md","content":"x"},{"path":"d.md","content":"y"}]}""", 3)]
    [InlineData("replace_symbol", """{"append":true,"symbolIds":["D","E"]}""", 4)]
    [InlineData("replace_symbol", """{"symbolIds":["D","E","F"]}""", 2)]
    public void Avoided_ByARetry_IsWhatItsTokenHeldAndWhatTheCallAdded(string tool, string arguments, int expected)
    {
        FileService.TextEdit[] edits = [new("a", "b", Path: "a.md"), new("c", "d", Path: "b.md"), new("e", "f", Path: "c.md")];
        var held = new RejectedEdit("r1", string.Empty, tool, ["a.md", "b.md", "c.md"], [], [], null, [], Edits: tool is "edit_text" ? edits : null);

        Assert.Equal(expected, RoundTrips.Avoided(tool, Parsed(arguments), "done", held));
    }

    [Theory]
    [InlineData("a.md  changedLines=1\nREFUSED b.md: InvalidArgument - x; remedy: y", null)]
    [InlineData("a.md  changedLines=1\nREFUSED c.md: InvalidArgument - x\nREFUSED C:\\b: c.md: PolicyViolation - the edit introduced 1", "PolicyViolation")]
    [InlineData("REFUSED files[2] S.resx: OutOfWorkspace - x", "OutOfWorkspace")]
    [InlineData("ERROR CompileRegression: x\nremedy: y\na.cs  1 of 2 edit(s) did not apply\nFAILED edit 2  InvalidArgument: z\nretryWith=r1", "CompileRegression")]
    [InlineData("+REFUSED b.md: PolicyViolation - in a diff", null)]
    [InlineData("REFUSED b.md: SomethingElse - x", null)]
    public void Prevented_IsTheRefusalOfAPartThatLandedNothing(string answer, string? code) => Assert.Equal(code, RefusedParts.Prevented(answer));

    private static Dictionary<string, JsonElement> Parsed(string arguments) =>
        JsonElement.Parse(arguments).EnumerateObject().ToDictionary(static argument => argument.Name, static argument => argument.Value, StringComparer.Ordinal);
}
