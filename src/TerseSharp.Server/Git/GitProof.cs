using TerseSharp.Server.Tools;

namespace TerseSharp.Server.Git;

internal sealed record GitProof(GitQuestion Question, GitPlace Place, GitMarks Marks, TreeTurn Turn, DateTimeOffset Started)
{
    private static readonly string[] Rules = [".gitattributes", ".gitignore"];

    public bool KnowsConfig { get; init; }

    public static async Task<GitProof?> StartedAsync(GitQuestion question, TreeTurn turn, CancellationToken cancellationToken)
    {
        if (await PlaceAsync(question, cancellationToken).ConfigureAwait(false) is not { } place)
            return null;

        var refs = question.ListsTags ? GitRefInputs.Every(place) : await GitRefInputs.OfAsync(place, question.Reference, cancellationToken).ConfigureAwait(false);
        var config = GitConfigBook.Of(place);

        return refs is not null && GitMarks.Of([.. refs.Concat(config ?? []).Concat(Local(question, place)).Distinct(PathBoundary.Comparer)]) is { } marks
            ? new(question, place, marks, turn, TimeProvider.System.GetUtcNow()) { KnowsConfig = config is not null }
            : null;
    }

    public GitMarks? Closed(string text)
    {
        if (!ReferenceEquals(Question.Turn(), Turn) || !Marks.Hold())
            return null;

        var folders = Question.IdLines is { } prefix ? GitIdFolders.Of(Place, text, prefix) : [];

        return GitMarks.Of(folders) is { } beside && Marks.And(beside) is var proven && proven.AreSettledBefore(Started) ? proven : null;
    }

    public async Task<GitProof?> WithConfigAsync(CancellationToken cancellationToken)
    {
        if (await GitConfigBook.LearnedAsync(Place, cancellationToken).ConfigureAwait(false) is not { } config)
            return null;

        return GitMarks.Of(config) is { } marks && marks.WereSettledBefore(Started) ? this with { Marks = Marks.And(marks), KnowsConfig = true } : null;
    }

    private static async Task<GitPlace?> PlaceAsync(GitQuestion question, CancellationToken cancellationToken)
    {
        if (GitPlace.TopOf(question.Root) is not { } top || await GitTools.GitLayoutAsync(question.Root, cancellationToken).ConfigureAwait(false) is not { } layout)
            return null;

        var place = new GitPlace(layout.Own, layout.Common, top);

        return place.IsSupported && !(question.ReadsTree && place.KeepsModulesOutside(question.Root)) ? place : null;
    }

    private static string[] Local(GitQuestion question, GitPlace place)
    {
        string[] index = question.ReadsIndex || question.ReadsTree ? [place.Index] : [];
        string[] above = question.ReadsTree ? [.. place.FoldersAbove(question.Root).SelectMany(static folder => Rules.Select(rule => Path.Join(folder, rule)))] : [];

        return [.. index, .. above];
    }
}
