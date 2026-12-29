using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LifetimeOwners
{
    public static bool IsApplicationLifetime(TypeDeclarationSyntax owner, RuleContext context) =>
        context.DeclaredBy(owner) is INamedTypeSymbol type && (type.Name is "App" or "Program" or "Startup" || IsLasting(type));

    public static bool IsDisposable(ITypeSymbol? type) =>
        RuleGuards.IsOrDerivesFrom(type, "System.IDisposable") || RuleGuards.IsOrDerivesFrom(type, "System.IAsyncDisposable");

    public static bool HasEnd(TypeDeclarationSyntax owner, RuleContext context) =>
        IsDisposable(context.DeclaredBy(owner) as ITypeSymbol)
        || LifetimeScope.Parts(owner, context)
            .SelectMany(static part => part.DescendantNodes())
            .Any(static node => node.IsKind(SyntaxKind.SubtractAssignmentExpression) && Teardown(node) is not null);

    public static string? Teardown(SyntaxNode node) =>
        node.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText is { } name && IsTeardown(name)
            ? name
            : null;

    private static bool IsTeardown(string name) =>
        name is "Dispose" or "DisposeAsync" || StartsWithWord(name, "Detach") || StartsWithWord(name, "Unsubscribe");

    private static bool StartsWithWord(string name, string word) =>
        name.StartsWith(word, StringComparison.Ordinal) && (name.Length == word.Length || char.IsUpper(name[word.Length]));

    private static bool IsLasting(INamedTypeSymbol type) =>
        HoldsItself(type)
        || DerivesFromApplication(type)
        || RuleGuards.IsOrDerivesFrom(type, "Microsoft.Extensions.Hosting.IHostedService");

    private static bool DerivesFromApplication(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.Name is "Application")
                return true;
        }

        return false;
    }

    private static bool HoldsItself(INamedTypeSymbol type) => type.GetMembers().Any(member => member switch
    {
        IFieldSymbol { IsStatic: true } field => SymbolEqualityComparer.Default.Equals(field.Type, type),
        IPropertySymbol { IsStatic: true } property => SymbolEqualityComparer.Default.Equals(property.Type, type),
        _ => false,
    });
}
