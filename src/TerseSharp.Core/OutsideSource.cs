namespace TerseSharp.Core;

public static class OutsideSource
{
    public static async Task<string> MembersAsync(string path, IReadOnlyList<string> symbolIds, SourceFormat format, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        var text = await File.ReadAllTextAsync(full, cancellationToken).ConfigureAwait(false);
        var root = Path.GetDirectoryName(full) ?? full;
        var response = new ResponseBuilder("get_symbol_source", string.Join(", ", symbolIds)).Verbose(format.Verbose);
        var answered = 0;

        response.Note(Tag(full));

        foreach (var symbolId in symbolIds)
        {
            var read = await SourceService.FromTextAsync(root, full, text, symbolId, [], format, cancellationToken).ConfigureAwait(false);

            answered += read.IsOk ? 1 : 0;
            response.Line(read.IsOk ? read.Value! : "NOT_RESOLVED " + symbolId + "\n" + read.Error!.Render());
        }

        return symbolIds.Count is 1 ? response.ToString() : response.Answered(answered, symbolIds.Count, "symbols").ToString();
    }

    public static async Task<Result<string>> OutlineAsync(string path, Func<string, string, Result<string>> outlined, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        var outline = outlined(full, await File.ReadAllTextAsync(full, cancellationToken).ConfigureAwait(false));

        return outline.IsOk ? Result.Ok(outline.Value! + "\n" + Tag(full)) : outline;
    }

    private static string Tag(string full) => "outside-workspace  " + full.Replace('\\', '/') + " - HEURISTIC, read from the file's own syntax";
}
