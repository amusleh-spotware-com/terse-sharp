using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TerseSharp.Core.Impact.SurfaceSyntax;

namespace TerseSharp.Core.Impact;

internal static class SurfaceHeaders
{
    public static void Spaces(BaseNamespaceDeclarationSyntax before, BaseNamespaceDeclarationSyntax after, SurfaceDelta delta)
    {
        if (!Same(before.Externs, after.Externs))
            delta.Widen();

        if (!Same(before.Usings, after.Usings))
            SurfaceComparison.Imported(before.Usings, after.Usings, delta);

        if (before.Members.Any() != after.Members.Any())
            delta.Widen();
    }

    public static void Types(TypeDeclarationSyntax before, TypeDeclarationSyntax after, SurfaceScope scope, SurfaceDelta delta)
    {
        var based = SyntaxFactory.AreEquivalent(before.BaseList, after.BaseList);

        if (based && IsMarked(before, after) && IsShaped(before, after))
            return;

        delta.Declare();

        if (!based || !IsHiddenClass(before, scope) || !IsHiddenClass(after, scope))
            delta.Widen();
    }

    public static void Values(EnumDeclarationSyntax before, EnumDeclarationSyntax after, SurfaceScope scope, SurfaceDelta delta)
    {
        if (SyntaxFactory.AreEquivalent(before, after))
            return;

        delta.Declare();

        if (scope.Hides(before) && scope.Hides(after))
            delta.Captures.Add(new(after.Identifier.ValueText, Within: null));
        else if (IsAppended(before, after))
            Appended(after, delta);
        else
            delta.Widen();
    }

    private static void Appended(EnumDeclarationSyntax type, SurfaceDelta delta)
    {
        delta.Names.Add(type.Identifier.ValueText);

        foreach (var member in type.Members)
            delta.Rebind(member.Identifier.ValueText);
    }

    public static bool IsHiddenClass(TypeDeclarationSyntax type, SurfaceScope scope) =>
        scope.Hides(type) && (type is ClassDeclarationSyntax || type.IsKind(SyntaxKind.RecordDeclaration));

    private static bool IsMarked(TypeDeclarationSyntax before, TypeDeclarationSyntax after) =>
        Same(before.AttributeLists, after.AttributeLists) && SyntaxFactory.AreEquivalent(before.Modifiers, after.Modifiers);

    private static bool IsShaped(TypeDeclarationSyntax before, TypeDeclarationSyntax after) =>
        SyntaxFactory.AreEquivalent(before.TypeParameterList, after.TypeParameterList)
        && SyntaxFactory.AreEquivalent(before.ParameterList, after.ParameterList)
        && Same(before.ConstraintClauses, after.ConstraintClauses);

    private static bool IsAppended(EnumDeclarationSyntax before, EnumDeclarationSyntax after) =>
        after.Members.Count > before.Members.Count
        && SyntaxFactory.AreEquivalent(before.WithMembers(default), after.WithMembers(default))
        && before.Members.Zip(after.Members).All(static pair => SyntaxFactory.AreEquivalent(pair.First, pair.Second));
}
