using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StreamUse
{
    private static readonly FrozenSet<string> Reads = new[]
    {
        nameof(Stream.Read), nameof(Stream.ReadAsync), nameof(Stream.ReadByte), nameof(Stream.ReadExactly), nameof(Stream.ReadExactlyAsync),
        nameof(Stream.CopyTo), nameof(Stream.CopyToAsync), nameof(Stream.Dispose), nameof(Stream.DisposeAsync),
    }.ToFrozenSet(StringComparer.Ordinal);

    public static bool IsOnlyRead(ObjectCreationExpressionSyntax stream, RuleContext context) =>
        stream.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax variable } ? IsReadLocal(variable, context) : IsPassedOn(stream, context);

    private static bool IsReadLocal(VariableDeclaratorSyntax variable, RuleContext context) =>
        context.DeclaredBy(variable) is ILocalSymbol local
        && variable.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member
        && member.DescendantNodes().OfType<IdentifierNameSyntax>().Where(use => SymbolEqualityComparer.Default.Equals(context.SymbolOf(use), local)).All(use => IsRead(use, context));

    private static bool IsRead(IdentifierNameSyntax use, RuleContext context) =>
        use.Parent is MemberAccessExpressionSyntax access ? Reads.Contains(access.Name.Identifier.ValueText) : IsPassedOn(use, context);

    private static bool IsPassedOn(ExpressionSyntax stream, RuleContext context) => RuleGuards.IsNamed(context.ConvertedTypeOf(stream), "System.IO.Stream");
}
