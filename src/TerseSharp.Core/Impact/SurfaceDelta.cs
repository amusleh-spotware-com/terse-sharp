using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal readonly record struct ChangedMember(MemberDeclarationSyntax? Before, MemberDeclarationSyntax? After)
{
    public bool InBodyOnly { get; init; }
}

internal readonly record struct HiddenName(string Name, TypeDeclarationSyntax? Within);

internal sealed class SurfaceDelta
{
    public bool Everything { get; private set; }

    public bool Declared { get; private set; }

    public bool Creations { get; private set; }

    public bool Imported { get; private set; }

    public HashSet<string> Spaces { get; } = [with(StringComparer.Ordinal)];

    public HashSet<string> Names { get; } = [with(StringComparer.Ordinal)];

    public HashSet<string> Rebound { get; } = [with(StringComparer.Ordinal)];

    public HashSet<string> Types { get; } = [with(StringComparer.Ordinal)];

    public List<HiddenName> Captures { get; } = [];

    public List<BaseTypeDeclarationSyntax> Arrivals { get; } = [];

    public List<TypeDeclarationSyntax> Created { get; } = [];

    public List<ChangedMember> Members { get; } = [];

    public bool Unseen => !Everything && !Creations && Names.Count + Types.Count + Spaces.Count is 0;

    public void Widen() => (Everything, Declared) = (true, true);

    public void Declare() => Declared = true;

    public void Import() => (Imported, Declared) = (true, true);

    public void Name(string name, string? type, bool binds)
    {
        Names.Add(name);

        if (binds)
            Rebound.Add(name);

        if (type is not null)
            Types.Add(type);
    }

    public void Create(TypeDeclarationSyntax type)
    {
        Creations = true;
        Created.Add(type);
        Attribute(type.Identifier.ValueText);
        Types.Add(type.Identifier.ValueText);
    }

    public void Attribute(string type) => Names.UnionWith(Spelled(type));

    public void Rebind(string name)
    {
        Names.UnionWith(Spelled(name));
        Rebound.UnionWith(Spelled(name));
    }

    public static string[] Spelled(string type)
    {
        const string Suffix = "Attribute";

        return type.Length > Suffix.Length && type.EndsWith(Suffix, StringComparison.Ordinal) ? [type, type[..^Suffix.Length]] : [type];
    }

    public void Merge(SurfaceDelta other)
    {
        Everything |= other.Everything;
        Declared |= other.Declared;
        Creations |= other.Creations;
        Imported |= other.Imported;
        Spaces.UnionWith(other.Spaces);
        Names.UnionWith(other.Names);
        Rebound.UnionWith(other.Rebound);
        Types.UnionWith(other.Types);
        Captures.AddRange(other.Captures);
        Arrivals.AddRange(other.Arrivals);
        Created.AddRange(other.Created);
        Members.AddRange(other.Members);
    }
}
