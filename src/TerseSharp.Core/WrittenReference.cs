using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class WrittenReference
{
    private const string AssemblyName = "terse-written-reference";

    private static readonly string[] Synthesized = ["Equals", "GetHashCode", "ToString", "PrintMembers", "Deconstruct", "EqualityContract"];

    public static SemanticModel ModelOf(SyntaxTree tree) => CSharpCompilation.Create(AssemblyName, [tree]).GetSemanticModel(tree);

    public static string IdentityOf(ISymbol symbol)
    {
        var id = SymbolId.From(symbol).Value;

        return symbol is INamespaceSymbol || symbol.DeclaringSyntaxReferences is not [var only] || only.GetSyntax() is MemberDeclarationSyntax { Modifiers: var modifiers } && modifiers.Any(SyntaxKind.PartialKeyword)
            ? id
            : string.Create(CultureInfo.InvariantCulture, $"{id}@{only.Span.Start}");
    }

    public static async Task<string?> OfAsync(LoadedWorkspace workspace, ISymbol symbol, CancellationToken cancellationToken)
    {
        if (symbol is INamespaceSymbol)
            return SymbolId.From(symbol).Value;

        if (symbol.DeclaringSyntaxReferences is not [var only] || await only.GetSyntaxAsync(cancellationToken).ConfigureAwait(false) is not { } node || HasSpecifier(node) || node.AncestorsAndSelf().Any(IsAwkward))
            return null;

        var id = IsWhollyWritten(symbol) ? SymbolId.From(symbol).Value : null;

        return SymbolReference.RoundTrips(symbol) ? await NamedAsync(workspace, symbol, Declaring(symbol, node), id, cancellationToken).ConfigureAwait(false) : id;
    }

    private static async Task<string?> NamedAsync(LoadedWorkspace workspace, ISymbol symbol, SyntaxNode node, string? id, CancellationToken cancellationToken)
    {
        var reference = SymbolReference.Abbreviated(symbol, overloaded: false);

        if (SymbolReference.Parse(reference) is not { } query || !SymbolReference.Matches(symbol, query))
            return null;

        return await SymbolLookup.IsWrittenOnlyInAsync(workspace, node, query, cancellationToken).ConfigureAwait(false) switch
        {
            true when !IsOverloaded(symbol) && !Synthesized.Contains(symbol.Name, StringComparer.Ordinal) => reference,
            false when node is not BaseTypeDeclarationSyntax || symbol is INamedTypeSymbol => id,
            _ => null,
        };
    }

    private static bool IsWhollyWritten(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.Constructor, Parameters.IsEmpty: true, ReturnsVoid: true, IsGenericMethod: false } => true,
        IPropertySymbol { Parameters.IsEmpty: true } or IFieldSymbol or IEventSymbol or INamedTypeSymbol => true,
        _ => false,
    };

    private static bool HasSpecifier(SyntaxNode node) => node is MethodDeclarationSyntax { ExplicitInterfaceSpecifier: not null } or BasePropertyDeclarationSyntax { ExplicitInterfaceSpecifier: not null };

    private static bool IsOverloaded(ISymbol symbol) => symbol.ContainingType is { } type && type.GetMembers(symbol.Name).Length > 1;

    private static bool IsAwkward(SyntaxNode node) => node is ExtensionBlockDeclarationSyntax || (node is BaseTypeDeclarationSyntax type && type.Modifiers.Any(SyntaxKind.FileKeyword));

    private static SyntaxNode Declaring(ISymbol symbol, SyntaxNode node) => symbol is IMethodSymbol { MethodKind: MethodKind.Constructor }
        ? node.AncestorsAndSelf().OfType<BaseTypeDeclarationSyntax>().First()
        : node;
}
