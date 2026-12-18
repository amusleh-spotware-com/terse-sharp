namespace TerseSharp.Server.Tools;

internal static class RollbackLine
{
    private const string Compile = "WARNING this edit introduces ";

    private const string Policy = "WARNING would be rolled back by policy";

    public static bool Compiled(string preview) => Opens(preview, Compile);

    public static bool Any(string preview) => Compiled(preview) || Opens(preview, Policy);

    private static bool Opens(string preview, string prefix)
    {
        foreach (var line in preview.AsSpan().EnumerateLines())
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}
