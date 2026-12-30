using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal enum SurfaceReach
{
    Dependents,
    Friends,
    Itself,
}

internal readonly record struct SurfaceScope(MemberDeclarationSyntax? Container, bool Hidden, SurfaceReach Reach)
{
    public bool InStruct => Container is not null && (Container.IsKind(SyntaxKind.StructDeclaration) || Container.IsKind(SyntaxKind.RecordStructDeclaration));

    public string? ContainerName => (Container as BaseTypeDeclarationSyntax)?.Identifier.ValueText;

    public SurfaceScope Within(MemberDeclarationSyntax container) =>
        this with { Container = container, Hidden = container is BaseNamespaceDeclarationSyntax ? Hidden : Hides(container) };

    public bool Hides(MemberDeclarationSyntax member) => Hidden || Reached(member) switch
    {
        _ when member is TypeDeclarationSyntax && SurfaceSyntax.IsPartial(member) && Written(member.Modifiers) is Accessibility.NotApplicable => false,
        Accessibility.Private => Reach is not SurfaceReach.Itself,
        Accessibility.Internal or Accessibility.ProtectedAndInternal => Reach is SurfaceReach.Dependents,
        _ => false,
    };

    public bool IsPrivate(MemberDeclarationSyntax member) => Reached(member) is Accessibility.Private;

    private Accessibility Reached(MemberDeclarationSyntax member) =>
        Written(member.Modifiers) is var written and not Accessibility.NotApplicable ? written : Default;

    private Accessibility Default => Container switch
    {
        InterfaceDeclarationSyntax or EnumDeclarationSyntax => Accessibility.Public,
        null or BaseNamespaceDeclarationSyntax => Accessibility.Internal,
        _ => Accessibility.Private,
    };

    private static Accessibility Written(SyntaxTokenList modifiers) =>
        (Has(modifiers, SyntaxKind.PublicKeyword), Has(modifiers, SyntaxKind.ProtectedKeyword), Has(modifiers, SyntaxKind.InternalKeyword), Has(modifiers, SyntaxKind.PrivateKeyword) || Has(modifiers, SyntaxKind.FileKeyword)) switch
        {
            (true, _, _, _) => Accessibility.Public,
            (_, true, _, true) => Accessibility.ProtectedAndInternal,
            (_, true, true, _) => Accessibility.ProtectedOrInternal,
            (_, true, _, _) => Accessibility.Protected,
            (_, _, true, _) => Accessibility.Internal,
            (_, _, _, true) => Accessibility.Private,
            _ => Accessibility.NotApplicable,
        };

    private static bool Has(SyntaxTokenList modifiers, SyntaxKind kind) => modifiers.Any(kind);
}
