using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class ExplicitMembers
{
    private static readonly ConditionalWeakTable<Compilation, ISymbol[]> Bound = [];

    public static ISymbol[]? Known(Compilation compilation) => Bound.TryGetValue(compilation, out var known) ? known : null;

    public static ISymbol[] Of(Compilation compilation, WrittenDeclaration[] declared, CancellationToken cancellationToken) => Bound.GetValue(
        compilation,
        asked => [.. declared.GroupBy(static declaration => declaration.Node.SyntaxTree).SelectMany(file => InFile(asked.GetSemanticModel(file.Key), file, cancellationToken)).Distinct<ISymbol>(SymbolEqualityComparer.Default)]);

    private static IEnumerable<ISymbol> InFile(SemanticModel model, IEnumerable<WrittenDeclaration> declared, CancellationToken cancellationToken) =>
        declared.SelectMany(declaration => declaration.Bound(model, cancellationToken));
}
