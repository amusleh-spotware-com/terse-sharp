namespace TerseSharp.Core;

public static partial class FileService
{
    public static async Task<Result<string>> PlannedTextAsync(LoadedWorkspace workspace, string path, bool force, CancellationToken cancellationToken)
    {
        var opened = await OpenedAsync(workspace, path, force, cancellationToken).ConfigureAwait(false);

        if (opened.Error is { } error)
            return Result.Fail<string>(error);

        var text = opened.Value.Before;

        return string.Equals(LineEndings.Adopt(text, LineEndings.Dominant(text)), text, StringComparison.Ordinal)
            ? Result.Ok(text)
            : Result.Fail<string>(Errors.Invalid(
                $"{path} mixes line endings, and landing it with the other edits would rewrite every one of them",
                "send the edits of that file in an edit_text call of their own, which keeps them, and the rest together"));
    }

    public static (string After, IReadOnlyList<string> Failed) Applied(string path, string text, IReadOnlyList<TextEdit> edits)
    {
        var request = new EditRequest(string.Empty, string.Empty, null, DryRun: false, Force: false, Verbose: false);
        var (after, failed, _, _) = Rewritten(text, edits, request, [], ElidedSearch.Literal(path));

        return (after, failed);
    }

    public static Result<string> Reworded(string path, string held, IReadOnlyList<TextEdit> edits)
    {
        var (after, failed) = Applied(path, held, edits);

        return failed.Count is 0
            ? Result.Ok(after)
            : Result.Fail<string>(Errors.Invalid(
                $"nothing was written, because the text held for '{path}' did not take every edit: {string.Join("; ", failed)}",
                "copy each oldText from the content you sent and pass the same token again, which still holds it unchanged"));
    }
}
