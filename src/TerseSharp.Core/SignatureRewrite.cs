using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class SignatureRewrite
{
    public static async Task<Result<SiteRewrite>> OfAsync(Solution solution, ISymbol symbol, SignatureText text, CancellationToken cancellationToken)
    {
        var reference = symbol.DeclaringSyntaxReferences.FirstOrDefault();
        var node = reference is null ? null : await reference.GetSyntaxAsync(cancellationToken).ConfigureAwait(false);

        if (node is not MethodDeclarationSyntax method || symbol is not IMethodSymbol target)
            return Result.Fail<SiteRewrite>(Errors.Invalid("the symbol is not a method", "pass a method symbol id"));

        var parsed = SyntaxFactory.ParseParameterList("(" + text.Parameters + ")");

        if (parsed.ContainsDiagnostics)
            return Result.Fail<SiteRewrite>(Errors.Invalid("the parameter list did not parse", "pass e.g. 'int count, string name'"));

        var values = ArgumentValues.Parse(text.Arguments, parsed, target);

        return (values.Error, solution.GetDocument(node.SyntaxTree)) switch
        {
            ({ } error, _) => Result.Fail<SiteRewrite>(error),
            (_, { } document) => Result.Ok(await CallSiteRewriter.RewrittenAsync(
                solution,
                new SignatureTarget(document, method, target),
                new SignatureChange([.. target.Parameters.Select(parameter => parameter.Name)], ParameterLayout.Kept(method.ParameterList, parsed), values.Value!),
                cancellationToken).ConfigureAwait(false)),
            _ => Result.Fail<SiteRewrite>(Errors.DocumentNotFound(node.SyntaxTree.FilePath)),
        };
    }

    public static async Task<Solution?> PlacedAsync(Solution solution, ISymbol symbol, SignatureText text, CancellationToken cancellationToken) =>
        await OfAsync(solution, symbol, text, cancellationToken).ConfigureAwait(false) is { Value: { Unplaced.Count: 0 } rewrite } ? rewrite.Solution : null;
}
