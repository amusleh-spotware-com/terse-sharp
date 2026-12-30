using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class RankedNames(Project[] projects, LocatedMatches[] found, LookupBounds bounds)
{
    private const int Groups = 4;
    private readonly int total = found.Sum(Size);

    public NamedDeclarations? Settled(QualifiedName asked)
    {
        var named = Named(found, asked.Name);
        var candidates = Array.FindAll(named, match => WrittenShape.MayBeIn(match.Declaration.Node, asked.Qualifier));

        if (IsSaturated(asked.Name))
            return new(candidates, IsSaturated: true);

        return total <= bounds.Ceiling && Distinct(named) <= bounds.Names && AreListed(candidates) ? new(candidates, IsSaturated: false) : null;
    }

    private static int Size(LocatedMatches matches) => matches.Written.Length + matches.Generated.Length + matches.Hidden;

    private static Located[] Named(IEnumerable<LocatedMatches> found, string name) => [.. found.SelectMany(static matches => matches.Found).Where(match => match.IsNamed(name))];

    private static int Distinct(Located[] named) => named.Select(static match => WrittenKey.Of(match.Declaration)).Distinct(StringComparer.Ordinal).Count();

    private bool IsSaturated(string name)
    {
        var reached = 0;
        var certain = found.TakeWhile(matches => (reached += Size(matches)) <= bounds.Ceiling);

        return Distinct(Array.FindAll(Named(certain, name), static match => GroupsOf(match) is [0])) > bounds.Names;
    }

    private bool AreListed(Located[] candidates)
    {
        if (total <= bounds.Window)
            return true;

        if (candidates is [])
            return false;

        var counted = Hidden();
        var level = Hidden();

        foreach (var (group, length) in found.SelectMany(static matches => matches.Found).SelectMany(static match => GroupsOf(match).Select(group => (group, match.Declaration.Name.Length))))
        {
            counted[group]++;
            level[group] += length <= candidates[0].Declaration.Name.Length ? 1 : 0;
        }

        return Array.TrueForAll(candidates, match => GroupsOf(match)[^1] is var last && counted.Take(last).Sum() + level[last] <= bounds.Window);
    }

    private int[] Hidden()
    {
        var hidden = new int[Groups];

        for (var index = 0; index < projects.Length; index++)
            hidden[TestScope.IsTest(projects[index]) ? 3 : 1] += found[index].Hidden;

        return hidden;
    }

    private static int[] GroupsOf(Located match)
    {
        var half = TestScope.IsTest(match.Document.Project) ? 2 : 0;

        return WrittenShape.IsPublic(match.Declaration.Node) switch
        {
            true => [half],
            false => [half + 1],
            _ => [half, half + 1],
        };
    }
}
