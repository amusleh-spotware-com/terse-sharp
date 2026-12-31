using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal sealed class TokenAliases(IEnumerable<Document> candidates)
{
    private bool? isGlobal;

    public static bool IsIn(SyntaxNode root, bool isGlobal) => root
        .DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
        .OfType<UsingDirectiveSyntax>()
        .Any(directive => directive.Alias?.Name.Identifier.ValueText is nameof(CancellationToken) && (!isGlobal || directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword)));

    public async ValueTask<bool> IsGlobalAsync(CancellationToken cancellationToken) => isGlobal ??= await FoundAsync(cancellationToken).ConfigureAwait(false);

    private async Task<bool> FoundAsync(CancellationToken cancellationToken)
    {
        foreach (var document in candidates)
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root && IsIn(root, isGlobal: true))
                return true;
        }

        return false;
    }
}
