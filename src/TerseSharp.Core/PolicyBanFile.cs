using System.Collections.Immutable;

namespace TerseSharp.Core;

internal readonly record struct BannedSymbols(ImmutableArray<BannedApi> Entries, int Malformed);

internal static class PolicyBanFile
{
    public const string Origin = "bans.file";

    public const long MaxBytes = 1024 * 1024;

    public static async Task<PolicyOptions> LoadedAsync(PolicyOptions options, string configPath, CancellationToken cancellationToken)
    {
        if (options.Bans.File is not { } file)
            return options;

        var path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(configPath) ?? "", file));
        var cleared = options with { Bans = options.Bans with { File = null, Files = options.Bans.Files.Add(BanFile.Stamped(path)) } };

        try
        {
            if (new FileInfo(path).Length > MaxBytes)
                return Ignoring(cleared, Origin + " " + file + " (is past the 1 MB ceiling)");

            var listed = BannedSymbolText.Parse(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), Origin);

            return Joined(cleared, listed, file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Ignoring(cleared, Origin + " " + file + " (could not be read)");
        }
    }

    private static PolicyOptions Joined(PolicyOptions options, BannedSymbols listed, string file)
    {
        var bans = options.Bans;
        var merged = options with { Bans = bans with { Apis = PolicyBanList.Merged([.. bans.Apis, .. listed.Entries, .. bans.Own]) } };
        var joined = bans.IsRuled || listed.Entries is [] ? merged : PolicyBanSettings.Raised(merged, PolicyRule.BannedApis, PolicyAction.Warn);

        return listed.Malformed is 0
            ? joined
            : Ignoring(joined, string.Create(CultureInfo.InvariantCulture, $"{Origin} {file} ({listed.Malformed} line(s) without a documentation id)"));
    }

    private static PolicyOptions Ignoring(PolicyOptions options, string entry) =>
        options with { Ignored = options.Ignored.Add(entry) };
}

internal static class BannedSymbolText
{
    private const string Comment = "//";

    public static BannedSymbols Parse(string text, string origin)
    {
        var entries = ImmutableArray.CreateBuilder<BannedApi>();
        var malformed = 0;

        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = Uncommented(raw.Trim());

            if (line.IsEmpty)
                continue;

            if (Entry(line) is { } entry)
                entries.Add(entry with { Origin = origin });
            else
                malformed++;
        }

        return new BannedSymbols(entries.ToImmutable(), malformed);
    }

    private static ReadOnlySpan<char> Uncommented(ReadOnlySpan<char> line)
    {
        if (line.StartsWith(Comment, StringComparison.Ordinal))
            return [];

        var comment = line.IndexOf(" " + Comment, StringComparison.Ordinal);

        return comment < 0 ? line : line[..comment].TrimEnd();
    }

    private static BannedApi? Entry(ReadOnlySpan<char> line)
    {
        var cut = line.IndexOf(';');
        var id = (cut < 0 ? line : line[..cut]).TrimEnd().ToString();

        return BanIds.IsId(id)
            ? new BannedApi(id, cut < 0 ? null : PolicyBanEntries.OneLine(line[(cut + 1)..].ToString()), PolicyAction.Warn)
            : null;
    }
}
