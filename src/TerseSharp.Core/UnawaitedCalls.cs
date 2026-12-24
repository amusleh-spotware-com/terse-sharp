using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class UnawaitedCalls
{
    private const string UnawaitedCall = "CS4014";

    public static ImmutableArray<Diagnostic> AsABuildReports(Compilation compilation, ImmutableArray<Diagnostic> reported, CancellationToken cancellationToken) =>
        reported.RemoveAll(diagnostic => diagnostic.Id is UnawaitedCall && IsHiddenByMetadata(compilation, diagnostic.Location, cancellationToken));

    private static bool IsHiddenByMetadata(Compilation compilation, Location location, CancellationToken cancellationToken)
    {
        if (location.SourceTree is not { } tree)
            return false;

        var call = tree.GetRoot(cancellationToken).FindNode(location.SourceSpan, getInnermostNodeForTie: true);
        var model = compilation.GetSemanticModel(tree);

        return model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol { IsAsync: true } callee
            && !SymbolEqualityComparer.Default.Equals(callee.ContainingAssembly, compilation.Assembly)
            && !CouldBeAwaited(call, callee, model.GetEnclosingSymbol(call.SpanStart, cancellationToken));
    }

    private static bool CouldBeAwaited(SyntaxNode call, IMethodSymbol callee, ISymbol? caller) =>
        callee.ReturnType.MetadataName is not ("IAsyncEnumerable`1" or "IAsyncEnumerator`1")
        && caller is IMethodSymbol { IsAsync: true } or IMethodSymbol { Name: WellKnownMemberNames.TopLevelStatementsEntryPointMethodName }
        && !IsInsideLock(call);

    private static bool IsInsideLock(SyntaxNode call) =>
        call.Ancestors().FirstOrDefault(static ancestor => ancestor is LockStatementSyntax or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax) is LockStatementSyntax;
}
