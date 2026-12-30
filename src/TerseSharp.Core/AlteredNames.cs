using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal readonly record struct DeclaredShape(string Container, string Name, string Shape, bool Confined)
{
    public NamelessShape? Nameless { get; init; }

    public string? Unwritten { get; init; }

    public string? Labels { get; init; }
}

internal static class AlteredNames
{
    public static DeclaredShape[] Between(IReadOnlyList<SyntaxNode> before, IReadOnlyList<SyntaxNode> after)
    {
        var gone = before.SelectMany(TypePaths).Except(after.SelectMany(TypePaths), StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);

        return
        [
            .. before.SelectMany(Shapes)
                .ExceptBy(after.SelectMany(Shapes).Select(Identity), Identity)
                .Where(declared => !gone.Contains(declared.Container)),
        ];
    }

    private static DeclaredShape Identity(DeclaredShape declared) => declared with { Confined = false, Nameless = null, Labels = null, Unwritten = null };

    private static IEnumerable<string> TypePaths(SyntaxNode root) =>
        Members(root).Where(static member => member is BaseTypeDeclarationSyntax && !IsPartial(member)).Select(static type => Path(type));

    private static bool IsPartial(MemberDeclarationSyntax type) => type.Modifiers.Any(SyntaxKind.PartialKeyword);

    private static IEnumerable<DeclaredShape> Shapes(SyntaxNode root) => Members(root).SelectMany(Shaped);

    private static IEnumerable<MemberDeclarationSyntax> Members(SyntaxNode root) => root
        .DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or BaseTypeDeclarationSyntax)
        .OfType<MemberDeclarationSyntax>();

    private static IEnumerable<DeclaredShape> Shaped(MemberDeclarationSyntax member)
    {
        var container = Path(member.Parent);
        var confined = Confined(member);
        var nameless = NamelessShape.Read(member);
        var labels = Labels(member);
        var unwritten = UnwrittenUses.Read(member);

        return Named(member)
            .Select(named => new DeclaredShape(container, named.Name, named.Shape, confined) { Nameless = nameless, Labels = labels, Unwritten = unwritten })
            .Concat(Positional(member));
    }

    private static IEnumerable<DeclaredShape> Positional(MemberDeclarationSyntax member) => member is RecordDeclarationSyntax { ParameterList: { } parameters }
        ? parameters.Parameters.Select(parameter => new DeclaredShape(Path(member), parameter.Identifier.ValueText, Text(parameter.Type), Confined: false))
        : [];

    private static IEnumerable<NamedShape> Named(MemberDeclarationSyntax member) => member switch
    {
        TypeDeclarationSyntax type => [new(type.Identifier.ValueText, "type " + Arity(type.TypeParameterList) + Types(type.ParameterList))],
        BaseTypeDeclarationSyntax type => [new(type.Identifier.ValueText, "type ")],
        DelegateDeclarationSyntax type => [new(type.Identifier.ValueText, Text(type.ReturnType) + Arity(type.TypeParameterList) + Parameters(type.ParameterList))],
        MethodDeclarationSyntax method => [new(method.Identifier.ValueText, Text(method.ReturnType) + Arity(method.TypeParameterList) + Parameters(method.ParameterList))],
        ConstructorDeclarationSyntax constructor => [new(constructor.Identifier.ValueText, "constructor" + Parameters(constructor.ParameterList))],
        IndexerDeclarationSyntax indexer => [new(NamelessShape.Indexer, Text(indexer.Type) + Parameters(indexer.ParameterList))],
        OperatorDeclarationSyntax applied => [new(applied.OperatorToken.ValueText, Text(applied.ReturnType) + Parameters(applied.ParameterList))],
        ConversionOperatorDeclarationSyntax converted => [new("(...)", converted.ImplicitOrExplicitKeyword.ValueText + " " + Text(converted.Type) + Parameters(converted.ParameterList))],
        PropertyDeclarationSyntax property => [new(property.Identifier.ValueText, Text(property.Type))],
        EventDeclarationSyntax declared => [new(declared.Identifier.ValueText, Text(declared.Type))],
        BaseFieldDeclarationSyntax field => field.Declaration.Variables.Select(variable => new NamedShape(variable.Identifier.ValueText, Text(field.Declaration.Type))),
        EnumMemberDeclarationSyntax value => [new(value.Identifier.ValueText, "value")],
        _ => [],
    };

    internal static string Path(SyntaxNode? node) => string.Join('.', node?.AncestorsAndSelf().Select(static scope => scope switch
    {
        BaseNamespaceDeclarationSyntax space => space.Name.ToString(),
        TypeDeclarationSyntax type => type.Identifier.ValueText + Arity(type.TypeParameterList),
        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
        _ => null,
    }).OfType<string>().Reverse() ?? []);

    private static string Arity(TypeParameterListSyntax? parameters) =>
        "`" + (parameters?.Parameters.Count ?? 0).ToString(CultureInfo.InvariantCulture);

    private static string Types(ParameterListSyntax? parameters) =>
        "(" + string.Join(',', parameters?.Parameters.Select(static parameter => Text(parameter.Type)) ?? []) + ")";

    private static string Parameters(BaseParameterListSyntax parameters) =>
        "(" + string.Join(',', parameters.Parameters.Select(static parameter => parameter.Modifiers.ToString() + " " + Text(parameter.Type) + " " + parameter.Identifier.ValueText)) + ")";

    private static string Text(SyntaxNode? node) => node is null ? string.Empty : string.Join(' ', node.DescendantTokens().Select(static token => token.ValueText));

    private static bool Confined(MemberDeclarationSyntax member) =>
        member.Parent is ClassDeclarationSyntax or StructDeclarationSyntax or RecordDeclarationSyntax
        && !IsPartial((TypeDeclarationSyntax)member.Parent)
        && !member.Modifiers.Any(static modifier => modifier.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.ProtectedKeyword);

    private readonly record struct NamedShape(string Name, string Shape);

    public static DeclaredShape[] Under(string tool, IReadOnlyList<SyntaxNode> before, IReadOnlyList<SyntaxNode> after) =>
        tool is "rename_symbol" ? Renamed(before, after) : Between(before, after);

    private static DeclaredShape[] Renamed(IReadOnlyList<SyntaxNode> before, IReadOnlyList<SyntaxNode> after)
    {
        var held = before.SelectMany(Shapes).CountBy(Typeless).ToDictionary();
        var left = after.SelectMany(Shapes).CountBy(Typeless).ToDictionary();

        return Array.FindAll(Between(before, after), declared => left.GetValueOrDefault(Typeless(declared)) < held[Typeless(declared)]);
    }

    private static DeclaredShape Typeless(DeclaredShape declared) => declared with { Container = string.Empty, Shape = string.Empty, Confined = false, Nameless = null, Unwritten = null };

    private static string? Labels(MemberDeclarationSyntax member) => member.ChildNodes().OfType<BaseParameterListSyntax>().FirstOrDefault() is { } parameters
        ? string.Join(',', parameters.Parameters.Select(static parameter => parameter.Identifier.ValueText))
        : null;
}
