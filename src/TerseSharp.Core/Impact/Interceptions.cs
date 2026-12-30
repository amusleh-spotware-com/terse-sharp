using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.Impact;

internal static class Interceptions
{
    private const string Feature = "Interceptors";
    private const string Attribute = "InterceptsLocation";
    private const string AttributeType = Attribute + "Attribute";

    private static readonly WantedWords Written = new(TextWords.Hashed([Attribute, AttributeType]), Creations: false);
    private static readonly ConditionalWeakTable<SyntaxTree, StrongBox<bool>> Marked = [];

    public static async Task<bool> AreHeldAsync(Project project, CancellationToken cancellationToken)
    {
        if (project.ParseOptions is not { Features.Keys: var features } || !features.Any(static feature => feature.StartsWith(Feature, StringComparison.Ordinal)))
            return false;

        var naming = await ImpactWords.Of(project.Solution).NamingAsync(project, Written, cancellationToken).ConfigureAwait(false);

        return (await EditedProject.TreesAsync(project, naming, cancellationToken).ConfigureAwait(false))
            .Concat(await GeneratedSources.TreesAsync(project, cancellationToken).ConfigureAwait(false))
            .Any(static tree => Marked.GetValue(tree, static held => new(Written.Wants(TextWords.From(held.GetText())) && Intercepts(held))).Value);
    }

    private static bool Intercepts(SyntaxTree tree) =>
        tree.GetRoot().DescendantTokens().Any(static token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText is Attribute or AttributeType);
}
