using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class JsonSelectionTests
{
    private const string Api = """
        {
          // servers first
          "openapi": "3.1.0",
          "servers": [
            { "url": "https://a.test" },
            { "url": "https://b.test" },
          ],
          "paths": {
            "/bonds": {
              "get": {
                "operationId": "listBonds"
              }
            },
            "/bonds/{id}": {}
          },
          "$defs": { "a.b": 7 }
        }
        """;

    [Theory]
    [InlineData("$.paths['/bonds'].get", "lines 10-12\n{\n        \"operationId\": \"listBonds\"\n      }")]
    [InlineData("$.servers[1].url", "lines 6-6\n\"https://b.test\"")]
    [InlineData("servers[0].url", "lines 5-5\n\"https://a.test\"")]
    [InlineData("$.openapi", "lines 3-3\n\"3.1.0\"")]
    [InlineData("$.paths./bonds/{id}", "lines 14-14\n{}")]
    [InlineData("$.$defs[\"a.b\"]", "lines 16-16\n7")]
    [InlineData("$defs['a.b']", "lines 16-16\n7")]
    public void Rendered_ForAPathThatResolves_PrintsTheRawNodeUnderItsLineRange(string path, string expected) =>
        Assert.Equal(expected, Selected(Api, path).Value);

    [Theory]
    [InlineData("$..get", "the recursive descent '..', at character 2")]
    [InlineData("$.paths.*", "the wildcard '*', at character 8")]
    [InlineData("$.servers[*]", "the wildcard '[*]', at character 10")]
    [InlineData("$.servers[?(@.url)]", "a filter '[?...]', at character 10")]
    [InlineData("$.servers[0:1]", "a slice '[a:b]', at character 10")]
    [InlineData("$.servers[-1]", "a negative index, at character 10")]
    [InlineData("$.servers[0,1]", "a union '[a,b]', at character 10")]
    [InlineData("$.paths['/bonds','/x']", "a union of names, at character 8")]
    [InlineData("$.paths[get]", "the unquoted name '[get]', at character 8")]
    [InlineData("$.servers[0", "a '[' that is never closed, at character 10")]
    [InlineData("$.paths['/bonds", "a quoted name that is never closed, at character 8")]
    [InlineData("$.", "an empty name, at character 2")]
    [InlineData("$['paths']get", "a name with no '.' before it, at character 11")]
    public void Rendered_ForAConstructOutsideTheGrammar_RefusesItByName(string path, string construct)
    {
        var error = Selected(Api, path).Error!;

        Assert.Equal("'select' does not support " + construct, error.Message);
        Assert.Equal(JsonPath.Grammar, error.Remedy);
    }

    [Theory]
    [InlineData("$.paths['/bond'].get", "no node at $.paths['/bond'] in 'api.json' - $.paths is an object with 2 keys: /bonds, /bonds/{id}")]
    [InlineData("$.nope", "no node at $.nope in 'api.json' - $ is an object with 4 keys: openapi, servers, paths, $defs")]
    [InlineData("$.servers[2].url", "no node at $.servers[2] in 'api.json' - $.servers is an array of 2 elements, addressed from [0]")]
    [InlineData("$.servers.url", "no node at $.servers.url in 'api.json' - $.servers is an array of 2 elements, addressed from [0]")]
    [InlineData("$.openapi.major", "no node at $.openapi.major in 'api.json' - $.openapi is a String value with nothing below it")]
    public void Rendered_ForAMissingPath_NamesTheDeepestResolvedPrefixAndWhatItHolds(string path, string expected) =>
        Assert.Equal(expected, Selected(Api, path).Error!.Message);

    [Fact]
    public void Rendered_ForAMissingKeyAmongMany_ListsTheClosestKeysFirstAndCountsTheRest()
    {
        var members = string.Join(',', Enumerable.Range(0, 30).Select(static index => $"\"other{index}\":{index}").Append("\"/bonds/last\":1"));

        var message = Selected("{" + members + "}", "$['/bonds']").Error!.Message;

        Assert.Contains("an object with 31 keys: /bonds/last, other0, ", message, StringComparison.Ordinal);
        Assert.EndsWith("other18 (+11 more)", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Rendered_BehindAByteOrderMarkAndMultiByteText_StillSlicesTheExactNode() =>
        Assert.Equal("lines 2-2\n[1, \"\u65E5\u672C\"]", Selected("\uFEFF{\"\u00E9\":\"\u65E5\u672C\",\r\n\"b\":[1, \"\u65E5\u672C\"]}", "$.b").Value);

    [Fact]
    public void Rendered_ForANodeOverTheCharacterBudget_ClipsItAndSaysHowToSeeTheRest()
    {
        var text = "{\"a\":\"" + new string('x', 500) + "\",\"b\":1}";

        Assert.Equal("lines 1-1\n1", Selected(text, "$.b", maxChars: 100).Value);
        Assert.EndsWith(
            "\nclipped at 100 of 502 characters - select a deeper node, raise maxChars= or maxLines=, or read lines=1-1",
            Selected(text, "$.a", maxChars: 100).Value,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Rendered_ForANodeOverTheLineBudget_NamesTheLinesThatAreLeft() =>
        Assert.EndsWith("or read lines=9-15", Selected(Api, "$.paths", maxLines: 1).Value, StringComparison.Ordinal);

    [Theory]
    [InlineData("<Project />", 1)]
    [InlineData("{\n  \"a\": oops\n}", 2)]
    [InlineData("", 1)]
    public void Rendered_ForTextThatIsNotJson_NamesTheLineThatDoesNotParse(string text, int line) =>
        Assert.Equal($"'api.json' does not parse as JSON at line {line}", Selected(text, "$.b").Error!.Message);

    [Fact]
    public void Rendered_BesideAnotherView_IsRefused()
    {
        var whole = new FileService.LineRange(0, 0, 2000);
        FileService.ReadRequest[] requests =
        [
            new(whole, true, null),
            new(whole, false, "## A"),
            new(whole, false, null, Tail: 5),
            new(whole, false, null, Columns: ["A"]),
            new(whole with { Start = 2 }, false, null),
            new(whole with { Spans = [new FileService.LineSpan(1, 2)] }, false, null),
        ];

        Assert.All(requests, static request => Assert.StartsWith(
            "'select' names the one JSON node to print",
            JsonSelection.Rendered(new JsonQuery("api.json", Api, "$.paths"), request, outside: false).Error!.Message,
            StringComparison.Ordinal));
    }

    private static Result<string> Selected(string text, string path, int maxChars = 4000, int maxLines = 2000) => JsonSelection.Rendered(
        new JsonQuery("api.json", text, path),
        new FileService.ReadRequest(new FileService.LineRange(0, 0, maxLines, maxChars), false, null),
        outside: false);
}
