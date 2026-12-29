using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class BanIds
{
    public const string Constructor = "#ctor";

    private const string AnyOverload = "(*)";

    private const int KindLength = 2;

    public static bool IsId(string id) =>
        id is ['T' or 'M' or 'P' or 'F' or 'E' or 'N', ':', _, ..] && !id.AsSpan().ContainsAny(' ', '\t');

    public static string SimpleName(string id)
    {
        var path = Head(id)[KindLength..];
        var owned = path.EndsWith("." + Constructor, StringComparison.Ordinal) ? path[..^(Constructor.Length + 1)] : path;
        var name = owned[(owned.LastIndexOf('.') + 1)..];
        var arity = name.IndexOf('`');

        return (arity < 0 ? name : name[..arity]).ToString();
    }

    public static string AllOverloads(string id)
    {
        var head = Head(id);
        var arity = head.IndexOf("``", StringComparison.Ordinal);

        return string.Concat(arity < 0 ? head : head[..arity], AnyOverload);
    }

    public static bool Resolves(string id, Compilation compilation) => id.EndsWith(AnyOverload, StringComparison.Ordinal)
        ? HasMember(id[KindLength..^AnyOverload.Length], compilation)
        : DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) is not null;

    private static bool HasMember(string path, Compilation compilation)
    {
        var dot = path.LastIndexOf('.');

        if (dot < 1 || DocumentationCommentId.GetFirstSymbolForDeclarationId("T:" + path[..dot], compilation) is not INamedTypeSymbol type)
            return false;

        var name = path[(dot + 1)..];

        return !type.GetMembers(name is Constructor ? WellKnownMemberNames.InstanceConstructorName : name).IsEmpty;
    }

    private static ReadOnlySpan<char> Head(string id)
    {
        var end = id.AsSpan().IndexOfAny('(', '~');

        return end < 0 ? id : id.AsSpan(0, end);
    }
}
