using System.Collections.Concurrent;

namespace TerseSharp.Server.Git;

internal static class GitConfigBook
{
    private static readonly TimeSpan RefusedFor = TimeSpan.FromMinutes(10);
    private static readonly ConcurrentDictionary<string, Known> Pages = new(PathBoundary.Comparer);
    private static readonly ConcurrentDictionary<string, DateTimeOffset> Refused = new(PathBoundary.Comparer);
    private static readonly ConcurrentDictionary<string, Task<string[]?>> Reading = new(PathBoundary.Comparer);
    private static readonly string[] Settings = ["config", "--list", "--show-origin", "-z"];
    private static readonly string[] Variables = ["var", "-l"];

    public static string[]? Of(GitPlace place) => Pages.TryGetValue(place.Own, out var known) && known.Marks.Hold() ? known.Inputs : null;

    public static async Task<string[]?> LearnedAsync(GitPlace place, CancellationToken cancellationToken)
    {
        if (Of(place) is { } known)
            return known;

        if (Refused.TryGetValue(place.Own, out var since) && TimeProvider.System.GetUtcNow() - since < RefusedFor)
            return null;

        try
        {
            return await Reading.GetOrAdd(place.Own, static (_, asked) => ReadAsync(asked, CancellationToken.None), place).WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Reading.TryRemove(place.Own, out _);
        }
    }

    private static async Task<string[]?> ReadAsync(GitPlace place, CancellationToken cancellationToken)
    {
        var started = TimeProvider.System.GetUtcNow();
        var settings = GitRunner.ReadAsync(place.Top, Settings, cancellationToken);
        var variables = await GitRunner.ReadAsync(place.Top, Variables, cancellationToken).ConfigureAwait(false);
        var inputs = Named(place, await settings.ConfigureAwait(false), variables);

        if (inputs is null || GitMarks.Of(inputs) is not { } marks)
        {
            Refused[place.Own] = started;

            return null;
        }

        if (marks.AreSettledBefore(started))
            Pages[place.Own] = new(inputs, marks);

        return inputs;
    }

    private static string[]? Named(GitPlace place, Result<string> settings, Result<string> variables) =>
        settings is { IsOk: true, Value: { } listed } && variables is { IsOk: true, Value: { } named } ? GitConfigInputs.Of(place, listed, named) : null;

    private sealed record Known(string[] Inputs, GitMarks Marks);
}
