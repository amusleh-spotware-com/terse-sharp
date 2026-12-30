using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core.Impact;

namespace TerseSharp.Core.CodeRules;

internal static class NamingProjects
{
    public static async Task ReadAsync(PolicyTarget target, PolicyOptions options, CancellationToken cancellationToken)
    {
        if (!options.Enforces(PolicyRule.SealedByDefault) && !options.Enforces(PolicyRule.ClosedByDefault))
            return;

        foreach (var document in target.Documents().DistinctBy(static document => document.Project.Id))
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root && root.DescendantNodes(DeclaredNameIndex.Container).Any(IsOpen))
                await ImpactWords.Of(target.Solution).ReadAsync(Derivations.Dependents(document.Project).Where(static project => project.TryGetCompilation(out _)), cancellationToken).ConfigureAwait(false);
        }
    }

    public static bool CanName(Project project, string name) => ImpactWords.Of(project.Solution).MayName(project, name);

    private static bool IsOpen(SyntaxNode node) =>
        node is ClassDeclarationSyntax or RecordDeclarationSyntax
        && node is TypeDeclarationSyntax { Modifiers: var modifiers }
        && !modifiers.Any(SyntaxKind.SealedKeyword)
        && !modifiers.Any(SyntaxKind.StaticKeyword);
}
