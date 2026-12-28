using Microsoft.CodeAnalysis.FindSymbols;

namespace TerseSharp.Core;

internal sealed class SourcePosition : IEqualityComparer<ReferenceLocation>
{
    public static readonly SourcePosition Instance = new();

    public static ReferenceLocation[] Distinct(IEnumerable<ReferenceLocation> locations) =>
    [
        .. locations
            .OrderBy(static location => location.Document.FilePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static location => location.Location.SourceSpan.Start)
            .ThenBy(static location => location.IsCandidateLocation ? 1 : 0)
            .Distinct(Instance),
    ];

    public bool Equals(ReferenceLocation left, ReferenceLocation right) =>
        left.Location.SourceSpan == right.Location.SourceSpan
        && string.Equals(PathOf(left), PathOf(right), StringComparison.OrdinalIgnoreCase);

    public int GetHashCode(ReferenceLocation location) =>
        HashCode.Combine(location.Location.SourceSpan, StringComparer.OrdinalIgnoreCase.GetHashCode(PathOf(location)));

    private static string PathOf(ReferenceLocation location) => location.Document.FilePath ?? location.Document.Name;
}
