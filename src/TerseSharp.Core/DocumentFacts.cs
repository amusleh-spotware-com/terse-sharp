using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record DocumentFacts(ulong[] Names, BaseLink[] Links, bool Prompted)
{
    public static readonly DocumentFacts Unknown = new([DeclaredNameMask.Everything], [], Prompted: true);

    public static DocumentFacts From(SyntaxNode root)
    {
        HashSet<ulong> names = [];
        List<BaseLink> links = [];
        var prompted = false;

        foreach (var node in root.DescendantNodes(DeclaredNameIndex.Container))
        {
            DeclaredNameIndex.Collect(node, names);
            prompted |= GeneratorPrompt.Marks(node);

            if (BaseLink.From(node) is { } link)
                links.Add(link);
        }

        return new DocumentFacts([.. names], [.. links], prompted);
    }

    public bool Declares(ulong wanted) => DeclaredNameMask.AnyCovers(Names, wanted);
}
