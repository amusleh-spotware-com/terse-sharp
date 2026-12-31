namespace TerseSharp.Core;

public static partial class FileService
{
    private static Result<BatchAnswer> RejectedBatch(LoadedWorkspace workspace, TerseError rejected, List<(string Path, Result<BatchEdit> Rewrite)> rewrites)
    {
        string[] misses = [.. rewrites.SelectMany(entry => Misses(workspace, entry.Path, entry.Rewrite))];

        return Result.Fail<BatchAnswer>(misses is [] ? rejected : rejected with { Remedy = string.Join('\n', misses.Prepend(rejected.Remedy)) });
    }

    private static string[] Misses(LoadedWorkspace workspace, string path, Result<BatchEdit> rewrite) => rewrite switch
    {
        { Error: { } refusal } => [Refused(path, refusal)],
        { Value: { Tally: { Failed.Count: > 0 } tally, Write: var write } } =>
        [
            string.Create(CultureInfo.InvariantCulture, $"{PositionFormat.Relative(workspace.Root, write.Full)}  {tally.Failed.Count} of {tally.Total} edit(s) did not apply"),
            .. tally.Failed,
        ],
        _ => [],
    };

    private static string Refused(string path, TerseError error) =>
        string.Create(CultureInfo.InvariantCulture, $"REFUSED {path}: {error.Code} - {error.Message}; remedy: {error.Remedy}");
}
