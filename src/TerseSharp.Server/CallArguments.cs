namespace TerseSharp.Server;

internal static class CallArguments
{
    private const string Remedy = "pass --json @<path to a file holding the JSON object>, relative to the current directory, or --json - to read it from standard input";

    public static async Task<Result<string?>> ResolveAsync(string? json, TextReader input, CancellationToken cancellationToken) =>
        json switch
        {
            "-" => Result.Ok<string?>(await input.ReadToEndAsync(cancellationToken).ConfigureAwait(false)),
            ['@'] => Result.Fail<string?>(Errors.Invalid("--json @ names no file", Remedy)),
            ['@', .. var path] => await FromFileAsync(path, cancellationToken).ConfigureAwait(false),
            _ => Result.Ok<string?>(json),
        };

    private static async Task<Result<string?>> FromFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            return Result.Ok<string?>(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Result.Fail<string?>(Errors.Invalid("--json @" + path + ": " + Reason(exception), Remedy));
        }
    }

    private static string Reason(Exception exception) =>
        exception is FileNotFoundException or DirectoryNotFoundException ? "file not found" : exception.Message;
}
