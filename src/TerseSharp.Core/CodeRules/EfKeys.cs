using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfKeys
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.PropertyDeclaration], Started),
    ];

    private static ImmutableArray<RuleHit> Started(SyntaxNode node, RuleContext context)
    {
        if (node is not PropertyDeclarationSyntax { Initializer.Value: InvocationExpressionSyntax made, Parent: TypeDeclarationSyntax owner } key || CallSyntax.NameOf(made.Expression) is not ("NewGuid" or "CreateVersion7") || !IsKey(key, owner))
            return [];

        if (context.Model is not { } model)
            return ExceptionSyntax.Candidate;

        return RuleGuards.IsNamed(context.TypeOf(made), "System.Guid") && context.DeclaredBy(owner) is INamedTypeSymbol type && IsMapped(type, model.Compilation, context.Token)
            ? [Hit(type.Name, key.Identifier.ValueText)]
            : [];
    }

    private static RuleHit Hit(string type, string key) => new(
        type + "." + key + " has a value before Add, so EF Core takes a new " + type + " found through a navigation for a stored row",
        "drop the initializer, EF Core fills a Guid key on Add; to keep it, map the key with ValueGeneratedNever()")
    {
        Advisory = true,
    };

    private static bool IsKey(PropertyDeclarationSyntax key, TypeDeclarationSyntax owner) =>
        (IsKeyName(key.Identifier.ValueText, owner.Identifier.ValueText) || HasMark(key, "Key")) && !HasMark(key, "DatabaseGenerated");

    private static bool IsKeyName(string name, string owner) => name is "Id" || string.Equals(name, owner + "Id", StringComparison.Ordinal);

    private static bool HasMark(PropertyDeclarationSyntax key, string mark) => key.AttributeLists
        .SelectMany(static list => list.Attributes)
        .Any(attribute => string.Equals(attribute.Name.GetLastToken().ValueText, mark, StringComparison.Ordinal));

    private static bool IsMapped(INamedTypeSymbol type, Compilation compilation, CancellationToken token)
    {
        var contexts = TypesIn(compilation.Assembly.GlobalNamespace).Where(EfNames.IsContext).ToArray();

        return contexts.Any(owner => EfNames.HasSetOf(owner, type)) && !contexts.Any(owner => KeepsKeys(owner, token));
    }

    private static bool KeepsKeys(INamedTypeSymbol owner, CancellationToken token) =>
        owner.DeclaringSyntaxReferences.Any(declared => ExceptionSyntax.Mentions(declared.GetSyntax(token), "ValueGeneratedNever"));

    private static IEnumerable<INamedTypeSymbol> TypesIn(INamespaceSymbol space) =>
        space.GetTypeMembers().Concat(space.GetNamespaceMembers().SelectMany(TypesIn));
}
