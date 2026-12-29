using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal readonly record struct SourceStamp(string Path, DateTime WrittenUtc)
{
    public static SourceStamp Taken(string path) => new(path, new FileInfo(path).LastWriteTimeUtc);
}

internal sealed record EvaluatedBuild(ProjectBuild Build, string[] Constants, bool ChoosesFiles, string[] Choices, SourceStamp[] Sources);

internal static class KnownBuilds
{
    private const int MaxRemembered = 1024;

    private static readonly ConcurrentDictionary<string, EvaluatedBuild> Builds = new(StringComparer.Ordinal);

    public static EvaluatedBuild? Find(ProjectBuild build) =>
        Builds.TryGetValue(Key(build), out var known) && Array.TrueForAll(known.Sources, static source => SourceStamp.Taken(source.Path) == source) ? known : null;

    public static EvaluatedBuild Kept(EvaluatedBuild evaluated)
    {
        if (Builds.Count >= MaxRemembered)
            Builds.Clear();

        return Builds[Key(evaluated.Build)] = evaluated;
    }

    private static string Key(ProjectBuild build) => string.Join(
        '|',
        build.Properties.OrderBy(static property => property.Key, StringComparer.Ordinal).Select(static property => property.Key + "=" + property.Value).Prepend(build.Path));
}
