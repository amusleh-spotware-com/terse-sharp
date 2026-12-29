using System.Collections.Immutable;

namespace TerseSharp.Core;

public sealed record BanScope(ImmutableArray<string> Paths, ImmutableArray<string> Except)
{
    public static BanScope Everywhere { get; } = new([], []);

    public bool IsEverywhere => Paths.IsEmpty && Except.IsEmpty;

    private PolicyOverride Included { get; } = new(Paths, []);

    private PolicyOverride Excluded { get; } = new(Except, []);

    public bool Covers(string path) => IsIncluded(path) && !IsExcluded(path);

    private bool IsIncluded(string path) => Paths.IsEmpty || Included.Match(path) is not null;

    private bool IsExcluded(string path) => !Except.IsEmpty && Excluded.Match(path) is not null;
}
