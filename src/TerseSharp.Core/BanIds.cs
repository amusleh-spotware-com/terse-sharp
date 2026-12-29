using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class BanIds
{
    public const string Constructor = "#ctor";

    private const string AnyOverload = "(*)";

    private const int KindLength = 2;

    private const string Setter = "set_";

    public static bool IsId(string id) =>
        id is ['T' or 'M' or 'P' or 'F' or 'E' or 'N', ':', _, ..] && !id.AsSpan().ContainsAny(' ', '\t');

    public static string SimpleName(string id)
    {
        var path = Head(id)[KindLength..];
        var owned = path.EndsWith("." + Constructor, StringComparison.Ordinal) ? path[..^(Constructor.Length + 1)] : path;
        var name = owned[(owned.LastIndexOf('.') + 1)..];
        var arity = name.IndexOf('`');
        var plain = arity < 0 ? name : name[..arity];

        return (IsSetter(id) ? plain[Setter.Length..] : plain).ToString();
    }

    public static bool IsSetter(string id) =>
        id.StartsWith("M:", StringComparison.Ordinal) && Head(id) is var head && head[(head.LastIndexOf('.') + 1)..].StartsWith(Setter, StringComparison.Ordinal);

    public static string AllOverloads(string id)
    {
        var head = Head(id);
        var arity = head.IndexOf("``", StringComparison.Ordinal);

        return string.Concat(arity < 0 ? head : head[..arity], AnyOverload);
    }

    public static bool Resolves(string id, Compilation compilation) =>
        (!id.EndsWith(AnyOverload, StringComparison.Ordinal) && DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) is not null)
        || HasMember(id, compilation);

    private static bool HasMember(string id, Compilation compilation)
    {
        var path = Head(id)[KindLength..];
        var dot = path.LastIndexOf('.');

        return dot > 0
            && DocumentationCommentId.GetFirstSymbolForDeclarationId(string.Concat("T:", path[..dot]), compilation) is INamedTypeSymbol type
            && type.GetMembers().Any(member => Names(id, member.GetDocumentationCommentId()));
    }

    private static bool Names(string id, string? member) =>
        member is { Length: > KindLength }
        && (string.Equals(id, member, StringComparison.Ordinal) || string.Equals(id, AllOverloads(member), StringComparison.Ordinal));

    private static ReadOnlySpan<char> Head(string id)
    {
        var end = id.AsSpan().IndexOfAny('(', '~');

        return end < 0 ? id : id.AsSpan(0, end);
    }
}
