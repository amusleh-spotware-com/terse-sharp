using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal readonly record struct WrittenDeclaration(SyntaxNode Node, string Name, int Segment = 0)
{
    public const string Indexer = "this[]";

    public bool IsExplicit => Specifier is not null;

    public string Interface => Specifier?.Name.ToString() ?? string.Empty;

    private ExplicitInterfaceSpecifierSyntax? Specifier => Node switch
    {
        MethodDeclarationSyntax method => method.ExplicitInterfaceSpecifier,
        BasePropertyDeclarationSyntax property => property.ExplicitInterfaceSpecifier,
        _ => null,
    };

    public IEnumerable<ISymbol> Bound(SemanticModel model, CancellationToken cancellationToken) => Node switch
    {
        BaseNamespaceDeclarationSyntax space => Outward(model.GetDeclaredSymbol(space, cancellationToken) as INamespaceSymbol, SpaceName.Segments(space.Name).Length - 1 - Segment) is { } named ? [named] : [],
        ParameterSyntax { Parent.Parent: RecordDeclarationSyntax type } => model.GetDeclaredSymbol(type, cancellationToken)?.GetMembers(Name).Where(static member => member is IPropertySymbol { IsImplicitlyDeclared: false }) ?? [],
        var node when model.GetDeclaredSymbol(node, cancellationToken) is { } symbol => [Defined(symbol)],
        _ => [],
    };

    private static ISymbol Defined(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { PartialDefinitionPart: { } definition } => definition,
        IPropertySymbol { PartialDefinitionPart: { } definition } => definition,
        IEventSymbol { PartialDefinitionPart: { } definition } => definition,
        _ => symbol,
    };

    private static INamespaceSymbol? Outward(INamespaceSymbol? space, int steps)
    {
        var current = space;

        for (var step = 0; step < steps; step++)
            current = current?.ContainingNamespace;

        return current;
    }
}
