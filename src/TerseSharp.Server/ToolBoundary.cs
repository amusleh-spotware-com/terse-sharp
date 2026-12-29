using System.Text.RegularExpressions;

namespace TerseSharp.Server;

public static class ToolBoundary
{
    public static string Run(Func<string> action)
    {
        try
        {
            return Announced(action());
        }
        catch (Exception exception)
        {
            return Announced(Render(exception));
        }
    }

    public static async Task<string> RunAsync(Func<Task<string>> action)
    {
        try
        {
            return Announced(await action().ConfigureAwait(false));
        }
        catch (Exception exception)
        {
            return Announced(Render(exception));
        }
    }

    private static bool IsExpected(Exception exception) => exception switch
    {
        AggregateException aggregate => aggregate.Flatten().InnerExceptions.All(IsExpected),
        OperationCanceledException => true,
        ObjectDisposedException => false,
        ArgumentException or InvalidOperationException or InvalidCastException or NotSupportedException
            or IOException or UnauthorizedAccessException or RegexMatchTimeoutException or FormatException => true,
        _ => false,
    };

    private static string Render(Exception exception)
    {
        var first = First(exception);

        return first switch
        {
            OperationCanceledException => Errors.Cancelled().Render(),
            _ when Errors.MissingSdk(exception) is { } missing => missing.Render(),
            _ when Errors.IsBuildHostFailure(exception) => Errors.Transient(first).Render(),
            _ when IsExpected(first) => Describe(first),
            _ => Errors.Internal(first).Render(),
        };
    }

    private static Exception First(Exception exception) =>
        exception is AggregateException aggregate && aggregate.Flatten().InnerExceptions is [var inner, ..]
            ? inner
            : exception;

    private static string Describe(Exception exception) => exception switch
    {
        WriteDeniedException denied => Errors.WriteDenied(denied.FilePath, denied.ReadOnly).Render(),
        UnencodableTextException unencodable => unencodable.Refusal.Render(),
        IOException locked when Errors.IsSharingViolation(locked) => Errors.Locked(locked).Render(),
        _ => Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name}: {exception.Message}"),
            "check the arguments; use search_symbols or find_files to get a valid id or path").Render(),
    };

    private static string Announced(string response) =>
        UpdateBanner.Take() is { } notice ? TrailingToken.Appended(response, notice) : response;
}
