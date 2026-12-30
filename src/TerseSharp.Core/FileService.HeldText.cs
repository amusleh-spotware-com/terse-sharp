namespace TerseSharp.Core;

public static partial class FileService
{
    public static Result<string> Reworded(string path, string held, IReadOnlyList<TextEdit> edits)
    {
        var request = new EditRequest(string.Empty, string.Empty, null, DryRun: false, Force: false, Verbose: false);
        var (after, failed, _, _) = Rewritten(held, edits, request, [], ElidedSearch.Literal(path));

        return failed.Count is 0
            ? Result.Ok(after)
            : Result.Fail<string>(Errors.Invalid(
                $"nothing was written, because the text held for '{path}' did not take every edit: {string.Join("; ", failed)}",
                "copy each oldText from the content you sent and pass the same token again, which still holds it unchanged"));
    }
}
