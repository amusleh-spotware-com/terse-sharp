using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TerseSharp.Core.Impact.SurfaceSyntax;

namespace TerseSharp.Core.Impact;

internal static class HiddenLeaf
{
    public static void Observe(MemberDeclarationSyntax member, SurfaceScope scope, SurfaceDelta delta)
    {
        if (member is BaseTypeDeclarationSyntax type)
            delta.Arrivals.Add(type);

        if (member is ConstructorDeclarationSyntax constructor && !scope.Hidden)
            Constructed(constructor, delta);

        if (IsCaptured(member))
            delta.Captures.AddRange(Captured(member).Select(name => new HiddenName(name, Confining(member, scope))));
    }

    private static IEnumerable<string> Captured(MemberDeclarationSyntax member) =>
        member is EnumMemberDeclarationSyntax value ? [value.Identifier.ValueText] : Names(member);

    private static bool IsCaptured(MemberDeclarationSyntax member) =>
        member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax or EnumMemberDeclarationSyntax || IsConstant(member);

    private static TypeDeclarationSyntax? Confining(MemberDeclarationSyntax member, SurfaceScope scope) =>
        scope.IsPrivate(member) && scope.Container is TypeDeclarationSyntax type && !IsPartial(type) ? type : null;

    private static void Constructed(ConstructorDeclarationSyntax constructor, SurfaceDelta delta)
    {
        if (constructor.Parent is TypeDeclarationSyntax { ParameterList: null } type && !IsStatic(constructor) && !type.Members.Any(member => member != constructor && IsInstance(member)))
            delta.Create(type);
    }

    private static bool IsInstance(MemberDeclarationSyntax member) => member is ConstructorDeclarationSyntax && !IsStatic(member);
}
