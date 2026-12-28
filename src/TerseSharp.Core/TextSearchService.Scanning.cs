using System.Text.RegularExpressions;

namespace TerseSharp.Core;

public static partial class TextSearchService
{
    private static async Task<Result<FileHits[]>> EachAsync(
        List<WorkspacePath> files,
        TextSearchRequest request,
        CancellationToken cancellationToken)
    {
        var matcher = TextMatcher.Create(request.Patterns, request.Regex, request.Word);
        var perFile = new FileHits[files.Count];

        try
        {
            await Parallel.ForEachAsync(
                Enumerable.Range(0, files.Count),
                ParallelWork.Options(cancellationToken),
                async (index, token) => perFile[index] = await TimedAsync(files[index], matcher, request, token).ConfigureAwait(false))
                .ConfigureAwait(false);

            return Result.Ok(perFile);
        }
        catch (PatternTimeoutException stopped)
        {
            return Result.Fail<FileHits[]>(stopped.Error);
        }
    }

    private static async Task<FileHits> TimedAsync(
        WorkspacePath file,
        TextMatcher matcher,
        TextSearchRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await ScanAsync(file, matcher, request, cancellationToken).ConfigureAwait(false);
        }
        catch (RegexMatchTimeoutException timeout)
        {
            throw new PatternTimeoutException(file.RelativePath, timeout);
        }
    }
}
