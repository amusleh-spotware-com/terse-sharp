using System.Text.Json;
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
    [InlineData("read_text", """{"paths":["a.md","b.md","c.md"]}""", "3 files\na.md\n1: x\nb.md\n1: x\nc.md\n1: x", 2)]
    [InlineData("read_text", """{"paths":["a.md","b.md","c.md"]}""", "1/3 files\na.md\n1: x\nnext: paths=[\"b.md\",\"c.md\"]", 0)]
    [InlineData("read_text", """{"paths":["a.md","b.md","c.md"]}""", "2/3 files\na.md\n1: x\nb.md\n1: x\nnext: startLine=2 (total=9)", 0)]
    [InlineData("read_text", """{"path":"a.md","paths":["b.md","a.md"]}""", "2 files\na.md\n1: x\nb.md\n1: x", 1)]
    [InlineData("read_text", """{"path":"a.md"}""", "1: x", 0)]
    [InlineData("read_text", """{"path":"a.md","ranges":["1","9"]}""", "1: x\n9: y", 0)]
    [InlineData("get_symbol_source", """{"symbolIds":["A.One","A.Two","A.Three"]}""", "3 symbols\nsrc/A.cs:1-2\nx\nsrc/A.cs:4-5\ny\nsrc/A.cs:7-8\nz", 0)]
    [InlineData("get_symbol_source", """{"symbolIds":["A.One","B.Two","Nope"]}""", "2/3 symbols\nsrc/A.cs:1-2\nx\nsrc/B.cs:4-5\ny\nNOT_RESOLVED Nope", 1)]
    [InlineData("edit_text", """{"edits":[{"path":"a.md"},{"path":"b.md"},{"path":"c.md"}]}""", "a.md  changedLines=1\nb.md  changedLines=1\nREFUSED c.md: InvalidArgument - x", 1)]
    public void Avoided_CountsOnlyWhatTheAnswerHolds(string tool, string arguments, string answer, int expected) =>
        Assert.Equal(expected, RoundTrips.Avoided(tool, Parsed(arguments), answer));

    private static Dictionary<string, JsonElement> Parsed(string arguments) =>
        JsonElement.Parse(arguments).EnumerateObject().ToDictionary(static argument => argument.Name, static argument => argument.Value, StringComparer.Ordinal);
}
