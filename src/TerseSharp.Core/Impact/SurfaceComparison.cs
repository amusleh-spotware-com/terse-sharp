using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TerseSharp.Core.Impact.SurfaceSyntax;

namespace TerseSharp.Core.Impact;

internal static class SurfaceComparison
{
    public static SurfaceDelta Between(SyntaxNode before, SyntaxNode after, SurfaceReach reach)
    {
        var delta = new SurfaceDelta();

        if ((before, after) is (CompilationUnitSyntax old, CompilationUnitSyntax edited))
            Units(old, edited, new(Container: null, Hidden: false, reach), delta);
        else
            delta.Widen();

        return delta;
    }

    private static void Units(CompilationUnitSyntax before, CompilationUnitSyntax after, SurfaceScope scope, SurfaceDelta delta)
    {
        if (!NullableContext.Same(before, after) || !Same(before.Externs, after.Externs) || !Same(before.AttributeLists, after.AttributeLists))
            delta.Widen();

        if (!Same(before.Usings, after.Usings))
            Imported(before.Usings, after.Usings, delta);

        SurfaceMembers.Compare(before.Members, after.Members, scope, delta);
    }

    private static void Imported(SyntaxList<UsingDirectiveSyntax> before, SyntaxList<UsingDirectiveSyntax> after, SurfaceDelta delta)
    {
        delta.Import();

        if (Moved(before, after).Concat(Moved(after, before)).Any(static directive => !IsPlain(directive)))
            delta.Widen();
    }

    private static IEnumerable<UsingDirectiveSyntax> Moved(SyntaxList<UsingDirectiveSyntax> from, SyntaxList<UsingDirectiveSyntax> to) =>
        from.Where(directive => !to.Any(held => SyntaxFactory.AreEquivalent(held, directive)));

    public static bool IsPlain(UsingDirectiveSyntax directive) =>
        directive.Alias is null && directive.GlobalKeyword.IsKind(SyntaxKind.None) && directive.StaticKeyword.IsKind(SyntaxKind.None);
}
