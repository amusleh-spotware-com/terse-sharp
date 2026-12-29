using System.Buffers;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string Unreadable = "*";

    private static readonly SearchValues<char> Slashes = SearchValues.Create("/\\");

    private static readonly string[] KnownFlags =
    [
        "--project", "--solution", "--no-restore", "--no-build", "--no-incremental", "--nologo", "--no-logo", "-nologo",
        "--no-dependencies", "--self-contained", "--sc", "--no-self-contained", "--use-current-runtime", "--ucr", "--force", "--interactive",
        "--disable-build-servers", "--blame", "--blame-crash", "--blame-hang", "-t", "--list-tests", "--verify-no-changes",
        "--no-hot-reload", "--non-interactive", "-q", "--quiet", "-m", "-restore", "-bl",
    ];

    private static GuardAim? Proven(string[] command, GuardSite site, GuardAim outside)
    {
        foreach (var part in command.Skip(1).SelectMany(Parts))
        {
            if (part is ['@', ..] || Expanded(part).AsSpan().ContainsAny(Undecidable))
                return null;

            if (Strayed(part, site) is { Served: true } stray)
                return stray;
        }

        return outside;
    }

    private static GuardAim? Strayed(string part, GuardSite site)
    {
        if (!part.AsSpan().ContainsAny(Slashes) && !NamesProject(part) && !IsBinary(part))
            return null;

        if (Located(site.Here, part) is not { } located)
            return null;

        var path = Path.GetFullPath(located);

        return new GuardAim(IsBinary(path) ? Path.GetDirectoryName(path) ?? path : path, site.Origin);
    }

    private static IEnumerable<string> Parts(string token)
    {
        yield return token;

        if (token.IndexOf('=') is >= 0 and var equal)
            yield return token[(equal + 1)..];

        if (token is ['-', ..] && token.IndexOf(':') is >= 0 and var colon)
            yield return token[(colon + 1)..];
    }

    private static bool IsBinary(string token) =>
        token.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || token.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    private static bool TakesUnknownValue(string option) =>
        option is ['-', ..] && option.AsSpan().IndexOfAny('=', ':') < 0 && !KnownFlags.Contains(option, StringComparer.Ordinal);
}
