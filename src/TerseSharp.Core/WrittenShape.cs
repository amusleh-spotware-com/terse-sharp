using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class WrittenShape
{
    public static bool IsType(SyntaxNode node) => node is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax;

    public static bool? IsPublic(SyntaxNode node)
    {
        var modifiers = Modifiers(node);

        if (node is EnumMemberDeclarationSyntax or ParameterSyntax or BaseNamespaceDeclarationSyntax || modifiers.Any(SyntaxKind.PublicKeyword))
            return true;

        if (IsHidden(modifiers))
            return false;

        if (Owner(node) is InterfaceDeclarationSyntax)
            return true;

        return modifiers.Any(SyntaxKind.PartialKeyword) ? null : false;
    }

    public static bool IsAlone(SyntaxNode node) => node is not (BaseNamespaceDeclarationSyntax or ParameterSyntax)
        && !Modifiers(node).Any(SyntaxKind.PartialKeyword)
        && node.Ancestors().OfType<BaseTypeDeclarationSyntax>().All(static type => type is not RecordDeclarationSyntax { ParameterList: not null } and not ExtensionBlockDeclarationSyntax && !type.Modifiers.Any(SyntaxKind.PartialKeyword));

    public static bool IsJoined(SyntaxNode node) => node is BaseNamespaceDeclarationSyntax || (node is TypeDeclarationSyntax type && type.Modifiers.Any(SyntaxKind.PartialKeyword));

    public static bool MayBeIn(SyntaxNode node, string? qualifier) => qualifier is null
        || node is BaseNamespaceDeclarationSyntax
        || node.Ancestors().Any(static ancestor => ancestor is ExtensionBlockDeclarationSyntax)
        || IsIn(node, qualifier);

    public static bool IsNamed(SyntaxNode node, string? qualifier)
    {
        var names = node.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(static type => type.Identifier.ValueText);
        var space = Space(node);

        return qualifier is null || SymbolReference.IsSuffix(string.Join('.', space.Length > 0 ? names.Prepend(space) : names), qualifier);
    }

    public static bool IsOfKind(SyntaxNode node, string? kind) => string.IsNullOrWhiteSpace(kind) || Array.Exists(Kinds(node), known => known.Equals(kind, StringComparison.OrdinalIgnoreCase));

    private static bool IsIn(SyntaxNode node, string qualifier)
    {
        var space = Space(node);
        var owners = string.Join('.', node.Ancestors().OfType<BaseTypeDeclarationSyntax>().Reverse().Select(static type => type.Identifier.ValueText));

        return (owners.Length > 0 && SymbolReference.IsSuffix(space.Length > 0 ? space + "." + owners : owners, qualifier))
            || (IsType(node) && SymbolReference.IsSuffix(space, qualifier));
    }

    private static string[] Kinds(SyntaxNode node) => node switch
    {
        RecordDeclarationSyntax record => ["type", "namedtype", "record", record.ClassOrStructKeyword.IsKind(SyntaxKind.StructKeyword) ? "struct" : "class"],
        ClassDeclarationSyntax => ["type", "namedtype", "class"],
        StructDeclarationSyntax => ["type", "namedtype", "struct"],
        InterfaceDeclarationSyntax => ["type", "namedtype", "interface"],
        EnumDeclarationSyntax => ["type", "namedtype", "enum"],
        DelegateDeclarationSyntax => ["type", "namedtype", "delegate"],
        BaseNamespaceDeclarationSyntax => ["namespace"],
        MethodDeclarationSyntax => ["method"],
        EventDeclarationSyntax or VariableDeclaratorSyntax { Parent.Parent: EventFieldDeclarationSyntax } => ["event"],
        VariableDeclaratorSyntax or EnumMemberDeclarationSyntax => ["field"],
        _ => ["property"],
    };

    private static bool IsHidden(SyntaxTokenList modifiers) =>
        modifiers.Any(static modifier => modifier.Kind() is SyntaxKind.PrivateKeyword or SyntaxKind.InternalKeyword or SyntaxKind.ProtectedKeyword or SyntaxKind.FileKeyword);

    private static SyntaxNode? Owner(SyntaxNode node) => node is VariableDeclaratorSyntax ? node.Parent?.Parent?.Parent : node.Parent;

    private static SyntaxTokenList Modifiers(SyntaxNode node) => node switch
    {
        VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax field } => field.Modifiers,
        MemberDeclarationSyntax member => member.Modifiers,
        _ => default,
    };

    public static string Space(SyntaxNode node) =>
        string.Join('.', node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().SelectMany(static space => SpaceName.Segments(space.Name)));
}
