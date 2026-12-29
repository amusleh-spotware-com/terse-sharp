namespace TerseSharp.Core;

internal readonly record struct ChosenEnding(string Text, bool Own);

internal static class NewFileEnding
{
    private const string EndOfLine = "end_of_line";

    public static async Task<ChosenEnding> ChooseAsync(string full, string content, string? workspaceEnding, CancellationToken cancellationToken)
    {
        if (workspaceEnding is not { } shared)
            return new(LineEndings.Dominant(content), Own: true);

        if (!IsShellScript(full))
            return new(shared, Own: false);

        return Declared(await FileEnding.OptionAsync(full, EndOfLine, cancellationToken).ConfigureAwait(false)) is { } declared
            ? new(declared, Own: false)
            : new(LineEndings.Dominant(content), Own: true);
    }

    private static bool IsShellScript(ReadOnlySpan<char> full) =>
        Path.GetExtension(full).Equals(".sh", StringComparison.OrdinalIgnoreCase);

    private static string? Declared(ReadOnlySpan<char> value) => value switch
    {
        _ when value.Equals("lf", StringComparison.OrdinalIgnoreCase) => LineEndings.Unix,
        _ when value.Equals("crlf", StringComparison.OrdinalIgnoreCase) => LineEndings.Windows,
        _ => null,
    };
}
