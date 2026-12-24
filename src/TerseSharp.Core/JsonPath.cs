using System.Buffers;

namespace TerseSharp.Core;

internal readonly record struct JsonStep(string? Name, int Index, int End);

internal static class JsonPath
{
    internal const string Grammar = "a path is $ followed by .name, ['name'] or [0] steps, e.g. $.paths['/bonds'].get or $.servers[0].url; a quoted name is taken literally";

    private static readonly SearchValues<char> StepStarts = SearchValues.Create(".[");

    internal static Result<List<JsonStep>> Parse(string path)
    {
        List<JsonStep> steps = [];
        var at = Rooted(path) ? 1 : 0;

        while (at < path.Length)
        {
            var step = path[at] is '[' ? Bracketed(path, at) : Dotted(path, at);

            if (!step.IsOk)
                return Result.Fail<List<JsonStep>>(step.Error!);

            steps.Add(step.Value);
            at = step.Value.End;
        }

        return Result.Ok(steps);
    }

    private static bool Rooted(ReadOnlySpan<char> path) => path is "$" or ['$', '.' or '[', ..];

    private static Result<JsonStep> Dotted(string path, int at)
    {
        var start = path[at] is '.' ? at + 1 : at;

        if (start == at && at > 0)
            return Unsupported("a name with no '.' before it", at);

        var rest = path.AsSpan(start);
        var length = rest.IndexOfAny(StepStarts) is >= 0 and var stop ? stop : rest.Length;

        return rest[..length] switch
        {
            [] when rest is ['.', ..] => Unsupported("the recursive descent '..'", at),
            [] => Unsupported("an empty name", at),
            "*" => Unsupported("the wildcard '*'", at),
            var name => Result.Ok(new JsonStep(new string(name), 0, start + length)),
        };
    }

    private static Result<JsonStep> Bracketed(string path, int at) => path.AsSpan(at + 1) switch
    {
        ['\'' or '"', .. var rest] => Quoted(rest, path[at + 1], at),
        var rest => Numbered(rest, at),
    };

    private static Result<JsonStep> Quoted(ReadOnlySpan<char> rest, char quote, int at)
    {
        var length = rest.IndexOf([quote, ']']);

        if (length < 0)
            return Unsupported("a quoted name that is never closed", at);

        return rest[..length].IndexOf([quote, ',']) >= 0
            ? Unsupported("a union of names", at)
            : Result.Ok(new JsonStep(new string(rest[..length]), 0, at + length + 4));
    }

    private static Result<JsonStep> Numbered(ReadOnlySpan<char> rest, int at)
    {
        var length = rest.IndexOf(']');

        if (length < 0)
            return Unsupported("a '[' that is never closed", at);

        return int.TryParse(rest[..length], NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            ? Result.Ok(new JsonStep(null, index, at + length + 2))
            : Unsupported(Named(rest[..length]), at);
    }

    private static string Named(ReadOnlySpan<char> inner) => inner switch
    {
        "*" => "the wildcard '[*]'",
        ['?', ..] => "a filter '[?...]'",
        ['-', ..] => "a negative index",
        _ when inner.Contains(':') => "a slice '[a:b]'",
        _ when inner.Contains(',') => "a union '[a,b]'",
        _ => string.Create(CultureInfo.InvariantCulture, $"the unquoted name '[{inner}]'"),
    };

    private static Result<JsonStep> Unsupported(string construct, int at) => Result.Fail<JsonStep>(Errors.Invalid(
        string.Create(CultureInfo.InvariantCulture, $"'select' does not support {construct}, at character {at + 1}"),
        Grammar));
}
