namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static Dictionary<string, string> Assignments(string text)
    {
        Dictionary<string, string> values = [with(StringComparer.Ordinal)];

        foreach (var pipeline in Pipelines(text))
        {
            if (Sequential(pipeline.Lead))
                Recorded(pipeline.Text, values, text);
        }

        return values;
    }

    private static IEnumerable<string> Passes(string text) =>
        Unrolled(text, 0) is not null && Pipelines(text).TrueForAll(pipeline => Enumerated(pipeline.Text, text))
            ? Enumerable.Range(0, MaxUnrolledWords).Select(pass => Unrolled(text, pass)).OfType<string>()
            : [text];

    private static Core? Inner(string segment, Dictionary<string, string> values)
    {
        if (Unwrapped(segment) is not { } unwrapped)
            return null;

        var inner = Filled(Straightened(Sheltered(unwrapped.Text)), values);

        return !unwrapped.Firmly && Unsettled(Resolved(inner, Bodiless(inner)) ?? inner) ? null : unwrapped with { Text = inner };
    }

    private static bool Unsettled(string text)
    {
        var quote = '\0';

        for (var index = 0; index < text.Length; index++)
        {
            quote = Quote(quote, text[index]);

            if (quote is not '\'' && Reference(text.AsSpan(index)).Width > 0)
                return true;
        }

        return false;
    }

    private static string? Sited(string inner, string? here, string? cwd)
    {
        if (string.Equals(here, cwd, StringComparison.Ordinal))
            return inner;

        var chained = Pipelines(inner).TrueForAll(static pipeline => pipeline.Lead is "" or "&&");
        var joint = chained ? "' && " : "'\n";

        return Quotable(here) && (chained || Directory.Exists(here)) ? "cd '" + here + joint + inner : null;
    }

    private static bool Quotable(string? folder) => folder is not null && !folder.Contains('\'');
}
