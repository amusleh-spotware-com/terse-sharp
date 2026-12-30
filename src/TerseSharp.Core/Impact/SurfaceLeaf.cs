using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TerseSharp.Core.Impact.SurfaceSyntax;

namespace TerseSharp.Core.Impact;

internal static class SurfaceLeaf
{
    private const string Demands = "SetsRequiredMembers";

    public static void Observe(MemberDeclarationSyntax member, SurfaceScope scope, SurfaceDelta delta, bool twinned)
    {
        delta.Declare();

        if (IsExplicit(member) || (scope.InStruct && Stores(member)))
            delta.Widen();
        else if (scope.Hides(member))
            HiddenLeaf.Observe(member, scope, delta);
        else if (WellKnown.Holds(member) || IsDemanded(member))
            delta.Widen();
        else
            Visible(member, delta, twinned);
    }

    private static bool IsDemanded(MemberDeclarationSyntax member) =>
        member.Modifiers.Any(SyntaxKind.RequiredKeyword)
        || (member.Parent is InterfaceDeclarationSyntax && IsStatic(member))
        || (member is ConstructorDeclarationSyntax && member.AttributeLists.ToString().Contains(Demands, StringComparison.Ordinal));

    private static void Visible(MemberDeclarationSyntax member, SurfaceDelta delta, bool twinned)
    {
        switch (member, member.Parent)
        {
            case (ConstructorDeclarationSyntax, TypeDeclarationSyntax type):
                delta.Create(type);
                break;
            case (BaseTypeDeclarationSyntax declared, _):
                Arrived(declared, delta);
                break;
            case (DelegateDeclarationSyntax declared, _) when !twinned:
                delta.Rebind(declared.Identifier.ValueText);
                break;
            case (MethodDeclarationSyntax or BasePropertyDeclarationSyntax or BaseFieldDeclarationSyntax, _) when !IsShifted(member, twinned):
                Named(member, delta);
                break;
            default:
                delta.Widen();
                break;
        }
    }

    private static bool IsShifted(MemberDeclarationSyntax member, bool twinned) =>
        member is IndexerDeclarationSyntax || (twinned && IsConstant(member));

    private static void Named(MemberDeclarationSyntax member, SurfaceDelta delta)
    {
        var owner = member.Parent as BaseTypeDeclarationSyntax;

        foreach (var name in Names(member))
        {
            if (ImplicitNames.Holds(member, name))
                delta.Widen();

            delta.Name(name, owner?.Identifier.ValueText, binds: IsConstant(member));
        }

        if (owner is InterfaceDeclarationSyntax)
            delta.Names.Add(owner.Identifier.ValueText);
    }

    private static void Arrived(BaseTypeDeclarationSyntax type, SurfaceDelta delta)
    {
        delta.Arrivals.Add(type);
        delta.Rebind(type.Identifier.ValueText);

        if (IsPartial(type))
            delta.Widen();

        if (type is ClassDeclarationSyntax { Members: var members } && IsStatic(type))
            Extended(members, delta);
    }

    private static void Extended(IEnumerable<MemberDeclarationSyntax> members, SurfaceDelta delta)
    {
        foreach (var member in members)
        {
            if (member is ExtensionBlockDeclarationSyntax)
                delta.Widen();

            if (member is MethodDeclarationSyntax method && IsExtension(method))
                Named(method, delta);
        }
    }

    private static bool IsExtension(MethodDeclarationSyntax method) =>
        method.ParameterList.Parameters is [var first, ..] && first.Modifiers.Any(SyntaxKind.ThisKeyword);
}
