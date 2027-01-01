using System.Text;
using TerseSharp.Server.Tools;

namespace TerseSharp.Server.Git;

internal static class GitTagReader
{
    private const string ShortName = "%(refname:short)";
    private const string FullName = "%(refname)";
    private const string Tags = "refs/tags/";
    private const string Remotes = "refs/remotes/";

    private static readonly string[] EveryRef = ["for-each-ref", "--format=" + FullName];
    private static readonly string[] Places = ["refs/", "refs/heads/", Remotes];

    public static async Task<GitRead> ReadAsync(GitQuestion question, CancellationToken cancellationToken)
    {
        string[] whole = [.. question.Arguments.Select(static argument => argument.Replace(ShortName, FullName, StringComparison.Ordinal))];
        var listing = GitRunner.ReadQueuedAsync(question.Root, whole, cancellationToken);
        var names = GitRunner.ReadAsync(question.Root, EveryRef, cancellationToken);
        var listed = await listing.ConfigureAwait(false);

        return await names.ConfigureAwait(false) is { IsOk: true, Value: { } known }
            && listed.Answer is { IsOk: true, Value: { } tags }
            && await GitTools.GitLayoutAsync(question.Root, cancellationToken).ConfigureAwait(false) is { } layout
            && Shortened(tags, known, [layout.Own, layout.Common]) is { } shortened
                ? listed with { Answer = Result.Ok(shortened) }
                : await GitRunner.ReadQueuedAsync(question.Root, question.Arguments, cancellationToken).ConfigureAwait(false);
    }

    internal static string? Shortened(string tags, string refs, string[] homes)
    {
        HashSet<string> known = [with(StringComparer.Ordinal), .. refs.Split('\n', StringSplitOptions.RemoveEmptyEntries)];
        var shortened = new StringBuilder(tags.Length);

        foreach (var range in tags.AsSpan().Split('\n'))
        {
            var line = tags.AsSpan(range);

            if (line.IsEmpty)
                continue;

            if (!line.StartsWith(Tags, StringComparison.Ordinal) || line.IndexOf(' ') is not (> 0 and var space) || IsAmbiguous(line[Tags.Length..space], known, homes))
                return null;

            shortened.Append(line[Tags.Length..]).Append('\n');
        }

        return shortened.ToString();
    }

    private static bool IsAmbiguous(ReadOnlySpan<char> name, HashSet<string> refs, string[] homes)
    {
        var known = refs.GetAlternateLookup<ReadOnlySpan<char>>();

        foreach (var place in Places)
        {
            if (known.Contains(string.Concat(place, name)))
                return true;
        }

        foreach (var home in homes)
        {
            if (Path.Exists(Path.Join(home, name)))
                return true;
        }

        return known.Contains(string.Concat(Remotes, name, "/HEAD"));
    }
}
