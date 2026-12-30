using System.Collections.Frozen;

namespace TerseSharp.Server;

internal readonly record struct ShellLauncher(string Valued, int Operands = 0)
{
    private static readonly FrozenDictionary<string, ShellLauncher> Known = new Dictionary<string, ShellLauncher>(StringComparer.OrdinalIgnoreCase)
    {
        ["xargs"] = new("InPLdsEa"),
        ["parallel"] = new("jPNnILadC"),
        ["time"] = new("fo"),
        ["nohup"] = new(string.Empty),
        ["nice"] = new("n"),
        ["ionice"] = new("cnpPu"),
        ["timeout"] = new("ks", 1),
        ["stdbuf"] = new("ioe"),
        ["setsid"] = new(string.Empty),
        ["watch"] = new("n"),
        ["sudo"] = new("ugpCThRDrt"),
        ["exec"] = new("a"),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private static readonly string[] ValuedNames =
        ["--max-args", "--max-procs", "--max-lines", "--delimiter", "--arg-file", "--max-chars", "--jobs", "--adjustment", "--signal", "--kill-after", "--interval", "--user"];

    public static int Skip(string name, ReadOnlySpan<string> words)
    {
        if (!Known.TryGetValue(name, out var launcher))
            return -1;

        var index = 0;

        while (index < words.Length && words[index] is ['-', _, ..] and not "--")
            index += launcher.TakesNext(words[index]) ? 2 : 1;

        index += launcher.Operands + (index < words.Length && words[index] is "--" ? 1 : 0);

        return index < words.Length ? index : -1;
    }

    private bool TakesNext(string option)
    {
        if (option.StartsWith("--", StringComparison.Ordinal))
            return ValuedNames.Contains(option, StringComparer.Ordinal);

        return option.AsSpan(1).IndexOfAny(Valued) == option.Length - 2;
    }
}
