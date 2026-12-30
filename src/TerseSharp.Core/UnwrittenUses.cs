using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class UnwrittenUses
{
    private const string Loop = "foreach";
    private const string Query = "a query";
    private const string Unsearched = " can use it without writing its name, which is not looked for in the code this load does not compile - load_workspace configuration= or targetFramework= loads the build that compiles it";

    private static readonly string[] QueryMethods = ["Select", "SelectMany", "Where", "Join", "GroupJoin", "GroupBy", "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending"];

    public static string[] Declared(ISymbol symbol) =>
        [.. symbol.DeclaringSyntaxReferences.Select(static reference => Read(reference.GetSyntax())).OfType<string>().Distinct(StringComparer.Ordinal)];

    public static string? Read(SyntaxNode declaration) => declaration switch
    {
        ConversionOperatorDeclarationSyntax => "a conversion",
        PropertyDeclarationSyntax { Identifier.ValueText: "Current", Parent: TypeDeclarationSyntax type } when IsEnumerator(type) => Loop,
        MethodDeclarationSyntax method when IsExtension(method) || !method.Modifiers.Any(SyntaxKind.StaticKeyword) => Called(method),
        _ => null,
    };

    public static async Task<string?> NotedAsync(string? found, OmittedScope scope, CancellationToken cancellationToken) =>
        scope.Reach.Unwritten is not [] && await HidesCodeAsync(scope, cancellationToken).ConfigureAwait(false)
            ? NamedLines.Joined(found, "NOTE " + string.Join(" or ", scope.Reach.Unwritten) + Unsearched)
            : found;

    private static async Task<bool> HidesCodeAsync(OmittedScope scope, CancellationToken cancellationToken)
    {
        var every = scope.Reach with { Names = [string.Empty], Partial = true, Shapes = [] };

        foreach (var document in ReachedSources.Under(scope.Workspace.Root, every))
        {
            if (await InactiveReferences.InactiveEverywhereAsync(scope.Workspace.Indexes.Inactive, scope.Edited, document, every, cancellationToken).ConfigureAwait(false) is not [])
                return true;
        }

        return !every.Confined && (await OmittedCandidates.OfAsync(scope, cancellationToken).ConfigureAwait(false)).Paths is not [];
    }

    private static string? Called(MethodDeclarationSyntax method) => (method.Identifier.ValueText, Arguments(method)) switch
    {
        ("GetEnumerator" or "MoveNext" or "GetAsyncEnumerator" or "MoveNextAsync", _) => Loop,
        ("Dispose" or "DisposeAsync", 0) => "using",
        ("GetAwaiter", 0) => "await",
        ("Deconstruct", > 0) => "a deconstruction",
        ("Add", > 0) when IsExtension(method) || IsCollection(method.Parent) => "a collection initializer",
        ("Cast", 0) => Query,
        (var name, > 0) when QueryMethods.Contains(name, StringComparer.Ordinal) && TakesLambda(method) => Query,
        _ => null,
    };

    private static int Arguments(MethodDeclarationSyntax method) =>
        method.ParameterList.Parameters.Count - (IsExtension(method) ? 1 : 0);

    private static bool IsExtension(MethodDeclarationSyntax method) =>
        method.ParameterList.Parameters is [var first, ..] && first.Modifiers.Any(SyntaxKind.ThisKeyword);

    private static bool IsEnumerator(TypeDeclarationSyntax type) =>
        type.Members.OfType<MethodDeclarationSyntax>().Any(static method => method.Identifier.ValueText is "MoveNext" or "MoveNextAsync");

    private static bool IsCollection(SyntaxNode? parent) =>
        parent is TypeDeclarationSyntax type && (type.BaseList is not null || type.Modifiers.Any(SyntaxKind.PartialKeyword));

    private static bool TakesLambda(MethodDeclarationSyntax method) => method.ParameterList.Parameters
        .SelectMany(static parameter => parameter.Type?.DescendantNodesAndSelf() ?? [])
        .Any(static node => node is GenericNameSyntax { Identifier.ValueText: "Func" or "Expression" });
}
