using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ForcedMember
{
    private const string AttributeSuffix = "Attribute";

    private static readonly FrozenSet<string> Interop =
        new[] { "DllImport", "LibraryImport", "UnmanagedCallersOnly", "ComImport", "GeneratedComInterface" }.ToFrozenSet(StringComparer.Ordinal);

    public static bool IsDictated(MemberDeclarationSyntax member, RuleContext context) =>
        IsSpelledOut(member) || IsInterop(member) || Implements(context.DeclaredBy(member));

    public static bool IsInterop(MemberDeclarationSyntax member) =>
        IsNative(member) || (member.Parent is TypeDeclarationSyntax owner && Carries(owner, Interop));

    public static bool IsPublic(MemberDeclarationSyntax member) =>
        member.Modifiers.Any(SyntaxKind.PublicKeyword) || member.Parent is InterfaceDeclarationSyntax;

    public static bool Carries(MemberDeclarationSyntax member, FrozenSet<string> attributes) => Carries(member.AttributeLists, attributes);

    public static bool Carries(SyntaxList<AttributeListSyntax> lists, FrozenSet<string> attributes) =>
        lists.SelectMany(static list => list.Attributes).Any(attribute => attributes.Contains(NameOf(attribute)));

    private static string NameOf(AttributeSyntax attribute)
    {
        var name = attribute.Name is QualifiedNameSyntax qualified ? qualified.Right.Identifier.ValueText : attribute.Name.GetFirstToken().ValueText;

        return name.EndsWith(AttributeSuffix, StringComparison.Ordinal) ? name[..^AttributeSuffix.Length] : name;
    }

    private static bool IsNative(MemberDeclarationSyntax member) =>
        member.Modifiers.Any(SyntaxKind.ExternKeyword) || Carries(member, Interop);

    private static bool IsSpelledOut(MemberDeclarationSyntax member) =>
        member.Modifiers.Any(SyntaxKind.OverrideKeyword)
        || member is MethodDeclarationSyntax { ExplicitInterfaceSpecifier: not null } or BasePropertyDeclarationSyntax { ExplicitInterfaceSpecifier: not null };

    private static bool Implements(ISymbol? symbol) =>
        symbol is { ContainingType: { TypeKind: not TypeKind.Interface } owner }
        && owner.AllInterfaces
            .SelectMany(contract => contract.GetMembers(symbol.Name))
            .Any(member => SymbolEqualityComparer.Default.Equals(owner.FindImplementationForInterfaceMember(member), symbol));
}
