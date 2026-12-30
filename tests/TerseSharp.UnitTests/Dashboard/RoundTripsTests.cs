using System.Text.Json;
using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class RoundTripsTests
{
    [Theory]
    [InlineData("read_text", """{"paths":["a.md","b.md","c.md"]}""", 2)]
    [InlineData("read_text", """{"path":"a.md","paths":["b.md","a.md"," b.md ",""]}""", 1)]
    [InlineData("read_text", """{"path":"a.md"}""", 0)]
    [InlineData("read_text", """{"path":"a.md","ranges":["1","9"]}""", 0)]
    [InlineData("read_text", """{"paths":["1","2","3","4","5","6","7","8","9","10","11","12"]}""", 9)]
    [InlineData("read_text", """{"paths":"a.md"}""", 0)]
    [InlineData("get_symbol_source", """{"symbolId":"A","symbolIds":["B","C"]}""", 2)]
    [InlineData("add_member", """{"typeSymbolIds":["A","B"],"declarations":["int x;","int y;"]}""", 1)]
    [InlineData("search_text", """{"queries":["a","b","c"],"paths":["src/**","tests/**"]}""", 2)]
    [InlineData("find_files", """{"glob":"*.cs","globs":["*.md"]}""", 1)]
    [InlineData("edit_text", """{"path":"a.md","edits":[{"oldText":"a","newText":"b"},{"oldText":"a","newText":"b"},{"oldText":"c","newText":"d"}]}""", 2)]
    [InlineData("edit_text", """{"toPath":"b.md","rows":[{"row":"1"},{"row":"2"}]}""", 1)]
    [InlineData("write_text", """{"files":[{"path":"a","content":""},{"path":"b","content":""},{"path":"a","content":"x"}]}""", 1)]
    [InlineData("resx_set", """{"path":"a.resx","entries":"One=1\n\nTwo=2\nThree=3"}""", 2)]
    [InlineData("resx_set", """{"files":[{"path":"a.resx","entries":"One=1\nTwo=2"},{"path":"b.resx","entries":"One=1"},{"path":"c.resx"}]}""", 2)]
    [InlineData("run_tests", """{"tests":["A","B","C","D"],"projects":["X","Y","Z"]}""", 2)]
    [InlineData("build", """{"projects":["X","Y"],"properties":["A=1","B=2","C=3"]}""", 1)]
    [InlineData("workspace_status", """{"guards":["ls","cat a"]}""", 1)]
    [InlineData("changed_files", """{"paths":["a","b"]}""", 0)]
    [InlineData("unknown", """{"paths":["a","b"]}""", 0)]
    public void Avoided_IsTheDistinctTargetsOfTheLongestBatchLessTheCallItself(string tool, string arguments, int expected) =>
        Assert.Equal(expected, RoundTrips.Avoided(tool, JsonElement.Parse(arguments).EnumerateObject().ToDictionary(static argument => argument.Name, static argument => argument.Value, StringComparer.Ordinal)));
}
