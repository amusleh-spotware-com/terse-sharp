namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] InputMarks = [":::", "::::", ":::+", "::::+"];

    private readonly record struct Core(string Text, bool Firmly);

    private static Core? Fully(string? text) => text is null ? null : new Core(text, false);

    private static Core? Firmly(string? text) => text is null ? null : new Core(text, true);

    private static string? Launched(string launcher, ReadOnlySpan<string> words)
    {
        if (ShellLauncher.Skip(launcher, words) is not (>= 0 and var start))
            return null;

        var rest = words[start..];
        var stop = rest.IndexOfAny(InputMarks);
        var command = stop < 0 ? rest : rest[..stop];

        return command is [['"' or '\'', ..] script, ..] && script.Contains(' ') ? Quotation(script) : string.Join(' ', command);
    }

    private static string? Block(string segment)
    {
        var open = segment.IndexOf('{');

        return open < 0
            ? null
            : segment[(open + 1)..].TrimEnd(Grouping).Replace("$_", "{}", StringComparison.Ordinal).Replace("$PSItem", "{}", StringComparison.OrdinalIgnoreCase);
    }
}
