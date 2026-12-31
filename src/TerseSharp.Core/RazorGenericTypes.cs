using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class RazorGenericTypes
{
    public static INamedTypeSymbol? Find(Compilation compilation, string name)
    {
        var dot = name.LastIndexOf('.');

        return Declaring(compilation.GlobalNamespace, dot < 0 ? [] : name.AsSpan(0, dot))
            ?.GetTypeMembers(name[(dot + 1)..])
            .Where(static type => type.Arity > 0)
            .MinBy(static type => type.Arity);
    }

    private static INamespaceSymbol? Declaring(INamespaceSymbol root, ReadOnlySpan<char> path)
    {
        if (path.IsEmpty)
            return root;

        var space = root;

        foreach (var part in path.Split('.'))
            space = space?.GetMembers(path[part].ToString()).OfType<INamespaceSymbol>().FirstOrDefault();

        return space;
    }
}
