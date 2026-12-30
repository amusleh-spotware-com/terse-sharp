using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal sealed class WrittenSignatures(SemanticModel model, IReadOnlySet<string> aliases, IReadOnlySet<string> interfaces, bool areFieldsShown)
{
    private static readonly FrozenSet<string> ShownDifferently = FrozenSet.Create(
        StringComparer.Ordinal,
        "Object", "String", "Boolean", "Char", "SByte", "Byte", "Int16", "UInt16", "Int32", "UInt32", "Int64", "UInt64", "Single", "Double", "Decimal",
        "Void", "IntPtr", "UIntPtr", "Nullable", "ValueTuple", "nint", "nuint", "dynamic", "var");

    public bool AreExact(SyntaxNode root) => root
        .DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
        .OfType<MemberDeclarationSyntax>()
        .Where(static member => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
        .All(IsExactType);

    private bool IsExactType(MemberDeclarationSyntax declaration) => declaration switch
    {
        EnumDeclarationSyntax => true,
        DelegateDeclarationSyntax { TypeParameterList: null } => true,
        RecordDeclarationSyntax { BaseList: not null } or ExtensionBlockDeclarationSyntax => false,
        TypeDeclarationSyntax { TypeParameterList: null } type => !type.Modifiers.Any(SyntaxKind.PartialKeyword) && type.Members.All(IsExactMember),
        _ => false,
    };

    private bool IsExactMember(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax { TypeParameterList: null, ExplicitInterfaceSpecifier: null } method => IsWritten(method.ReturnType) && AreExactParameters(method),
        ConstructorDeclarationSyntax constructor => AreExactParameters(constructor),
        PropertyDeclarationSyntax { ExplicitInterfaceSpecifier: null } property => IsWritten(property.Type),
        EventDeclarationSyntax { ExplicitInterfaceSpecifier: null } raised => IsWritten(raised.Type),
        BaseFieldDeclarationSyntax field => !areFieldsShown || IsWritten(field.Declaration.Type),
        BaseTypeDeclarationSyntax or DelegateDeclarationSyntax => true,
        _ => false,
    };

    private bool AreExactParameters(BaseMethodDeclarationSyntax method)
    {
        if (method.ParameterList.Parameters.Count is 0)
            return true;

        var isOverloaded = model.GetDeclaredSymbol(method) is { ContainingType: { } type, Name: var name } && type.GetMembers(name).Length > 1;

        return method.ParameterList.Parameters.All(parameter => IsExactParameter(parameter, isOverloaded));
    }

    private bool IsExactParameter(ParameterSyntax parameter, bool isOverloaded) =>
        parameter is { AttributeLists.Count: 0, Type: { } type }
        && (isOverloaded ? IsWrittenInAnOverload(type) : IsWritten(type))
        && (parameter.Default is null || IsExactDefault(parameter.Default.Value, type));

    private bool IsWrittenInAnOverload(TypeSyntax type) =>
        IsKeyword(type) || (IsWritten(type) && !MayInheritANestedType(type) && !type.DescendantNodesAndSelf().Any(ShowsMoreThanItsName));

    private bool ShowsMoreThanItsName(SyntaxNode node) => node switch
    {
        QualifiedNameSyntax or NullableTypeSyntax => true,
        SimpleNameSyntax name => model.GetSymbolInfo(name).Symbol is { ContainingType: not null },
        _ => false,
    };

    private bool MayInheritANestedType(SyntaxNode node) =>
        aliases.Contains(GlobalAliases.StaticUsing) || node.Ancestors().OfType<TypeDeclarationSyntax>().Any(type => type.BaseList is { } bases && type is not StructDeclarationSyntax && !(type is ClassDeclarationSyntax && KnownInterfaces.AreAll(bases, interfaces)));

    private bool IsExactDefault(ExpressionSyntax value, TypeSyntax type) => value switch
    {
        LiteralExpressionSyntax when IsKeyword(type) => true,
        LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NullLiteralExpression) => model.GetTypeInfo(type).Type is { TypeKind: not TypeKind.Error } known && !HoldsUnknown(known),
        _ => false,
    };

    private static bool HoldsUnknown(ITypeSymbol type) => type is INamedTypeSymbol { ConstructedFrom.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [{ TypeKind: TypeKind.Error }] };

    private static bool IsKeyword(TypeSyntax type) => type switch
    {
        PredefinedTypeSyntax => true,
        NullableTypeSyntax nullable => IsKeyword(nullable.ElementType),
        ArrayTypeSyntax array => IsKeyword(array.ElementType),
        _ => false,
    };

    private bool IsWritten(TypeSyntax type) => type switch
    {
        PredefinedTypeSyntax => true,
        NullableTypeSyntax nullable => IsWritten(nullable.ElementType),
        ArrayTypeSyntax array => IsWritten(array.ElementType),
        TupleTypeSyntax tuple => tuple.Elements.All(element => IsWritten(element.Type)),
        QualifiedNameSyntax { Left: not AliasQualifiedNameSyntax } qualified => IsWritten(qualified.Right),
        GenericNameSyntax generic => IsPlain(generic.Identifier) && generic.TypeArgumentList.Arguments.All(IsWritten),
        IdentifierNameSyntax name => IsPlain(name.Identifier),
        _ => false,
    };

    private bool IsPlain(SyntaxToken identifier) =>
        !ShownDifferently.Contains(identifier.ValueText) && !aliases.Contains(identifier.ValueText);
}
