using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal static partial class PolicyMoves
{
    [GeneratedRegex(@"\w+")]
    private static partial Regex Word { get; }

    public static async Task<PolicyFinding[]> SettledAsync(PolicyTarget before, PolicyTarget after, IReadOnlyList<PolicyFinding> held, PolicyFinding[] introduced, CancellationToken cancellationToken) =>
        held.Count is 0 || introduced is []
            ? introduced
            : Settled(held, introduced, await DeclaredAsync(before, cancellationToken).ConfigureAwait(false), await DeclaredAsync(after, cancellationToken).ConfigureAwait(false));

    public static PolicyFinding[] Settled(PolicySource source, string display, IReadOnlyList<PolicyFinding> held, PolicyFinding[] introduced, CancellationToken cancellationToken) =>
        held.Count is 0 || introduced is []
            ? introduced
            : Settled(held, introduced, Declared(source.Before, display, cancellationToken), Declared(source.After, display, cancellationToken));

    private static PolicyFinding[] Settled(IReadOnlyList<PolicyFinding> held, PolicyFinding[] introduced, HashSet<string> earlier, HashSet<string> later)
    {
        var moved = held
            .Where(finding => !later.Contains(PlaceOf(finding)))
            .CountBy(SubjectOf)
            .ToDictionary();

        return [.. introduced.Where(finding => earlier.Contains(PlaceOf(finding)) || !PolicyGate.Take(moved, SubjectOf(finding)))];
    }

    private static async Task<HashSet<string>> DeclaredAsync(PolicyTarget target, CancellationToken cancellationToken)
    {
        HashSet<string> places = [];

        foreach (var document in target.Documents())
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root)
                places.UnionWith(Declared(root, PositionFormat.Relative(target.Root, document.FilePath)));
        }

        return places;
    }

    private static HashSet<string> Declared(string text, string path, CancellationToken cancellationToken) =>
        [.. Declared(CSharpSyntaxTree.ParseText(text, cancellationToken: cancellationToken).GetRoot(cancellationToken), path)];

    private static IEnumerable<string> Declared(SyntaxNode root, string path) => root
        .DescendantNodes()
        .Where(DeclarationName.IsNamed)
        .Prepend(root)
        .Select(node => PlaceOf(path, DeclarationName.Of(node)));

    private static string PlaceOf(PolicyFinding finding) => PlaceOf(finding.Path, finding.Declaration);

    private static string PlaceOf(string path, string declaration) => path + "|" + declaration;

    private static MovedSubject SubjectOf(PolicyFinding finding) =>
        new(finding.Id, finding.Shape, PolicyBaseline.JudgesAName(finding.Rule) ? finding.Measured : Unnamed(finding));

    private static string Unnamed(PolicyFinding finding)
    {
        var names = finding.Declaration.Split('.');

        return Word.Replace(finding.Measured, match => names.Contains(match.Value) ? "_" : match.Value);
    }

    private readonly record struct MovedSubject(string Id, string? Shape, string Measured);
}
