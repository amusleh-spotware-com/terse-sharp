namespace TerseSharp.Core;

internal readonly record struct JsonQuery(string Label, string Text, string Path);

internal static class JsonSelection
{
    private const char ByteOrderMark = (char)0xFEFF;

    internal static Result<string> Rendered(JsonQuery asked, FileService.ReadRequest request, bool outside)
    {
        if (Viewed(request) || Ranged(request))
        {
            return Result.Fail<string>(Errors.Invalid(
                "'select' names the one JSON node to print, and a line range or a markdown view was passed beside it",
                "pass select= on its own, or drop it and keep the other view"));
        }

        var query = asked with { Text = asked.Text.TrimStart(ByteOrderMark) };
        var steps = JsonPath.Parse(query.Path);

        if (!steps.IsOk)
            return Result.Fail<string>(steps.Error!);

        var located = JsonWalk.Located(query, steps.Value!);

        return located.IsOk
            ? Result.Ok(Shown(query, located.Value, request, outside))
            : Result.Fail<string>(located.Error!);
    }

    private static bool Viewed(FileService.ReadRequest request) =>
        request.Headings || request.Section is { Length: > 0 } || request.Columns is { Count: > 0 };

    private static bool Ranged(FileService.ReadRequest request) =>
        request.Tail > 0 || request.Range is not { Start: <= 0, End: <= 0, Spans: null or { Count: 0 } };

    private static string Shown(JsonQuery query, Range node, FileService.ReadRequest request, bool outside)
    {
        var body = query.Text.AsSpan(node);
        var first = Breaks(query.Text.AsSpan(..node.Start)) + 1;
        var last = first + Breaks(body);
        var fitted = Fitted(body, request.Range);
        var response = new ResponseBuilder("read_text", query.Label).Verbose(request.Verbose);

        response.Note(string.Create(CultureInfo.InvariantCulture, $"lines {first}-{last}{(outside ? "  outside-workspace" : string.Empty)}"));
        response.Line(new string(body[..fitted]).Replace("\r\n", "\n", StringComparison.Ordinal));

        if (fitted < body.Length)
            response.Note(Clipped(fitted, body.Length, first + Breaks(body[..fitted]), last));

        return response.ToString();
    }

    private static string Clipped(int fitted, int length, int next, int last) => string.Create(
        CultureInfo.InvariantCulture,
        $"clipped at {fitted} of {length} characters - select a deeper node, raise maxChars= or maxLines=, or read lines={next}-{last}");

    private static int Breaks(ReadOnlySpan<char> text) => text.Count('\n');

    private static int Fitted(ReadOnlySpan<char> body, FileService.LineRange range)
    {
        var bounded = Math.Min(body.Length, range.Budget);
        var walked = 0;

        for (var lines = 0; lines < range.MaxLines && walked < bounded; lines++)
            walked = body[walked..bounded].IndexOf('\n') is >= 0 and var stop ? walked + stop + 1 : bounded;

        return walked;
    }
}
