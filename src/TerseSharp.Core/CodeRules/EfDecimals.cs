using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfDecimals
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.EfCore, [SyntaxKind.InvocationExpression], Mapped),
        new(PolicyRule.EfCore, [SyntaxKind.Attribute], Marked),
    ];

    private static ImmutableArray<RuleHit> Mapped(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: LiteralExpressionSyntax type }] } call || CallSyntax.NameOf(call.Expression) is not "HasColumnType" || !IsUnsized(type))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return EfPropertyChain.Stands(call, "HasPrecision") && EfNames.IsEf(context.SymbolOf(call)) && CutsDigits(node, context)
            ? [Hit(type, "HasColumnType(\"decimal(18,2)\")")]
            : [];
    }

    private static ImmutableArray<RuleHit> Marked(SyntaxNode node, RuleContext context)
    {
        if (node is not AttributeSyntax { ArgumentList: { } given } column || NamedType(given) is not { } type || !IsUnsized(type))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        return RuleGuards.IsNamed(context.SymbolOf(column)?.ContainingType, "System.ComponentModel.DataAnnotations.Schema.ColumnAttribute") && !HasPrecision(column) && CutsDigits(node, context)
            ? [Hit(type, "TypeName = \"decimal(18,2)\"")]
            : [];
    }

    private static RuleHit Hit(LiteralExpressionSyntax type, string sized) =>
        new("the column type " + type + " has no size, so SQL Server keeps no digit after the point", sized + ", with the digits the values need");

    private static LiteralExpressionSyntax? NamedType(AttributeArgumentListSyntax given) =>
        given.Arguments.FirstOrDefault(static argument => argument.NameEquals?.Name.Identifier.ValueText is "TypeName")?.Expression as LiteralExpressionSyntax;

    private static bool IsUnsized(LiteralExpressionSyntax type) => type.Token.Value is string text
        && (text.Equals("decimal", StringComparison.OrdinalIgnoreCase) || text.Equals("numeric", StringComparison.OrdinalIgnoreCase));

    private static bool HasPrecision(AttributeSyntax column) => column.Parent?.Parent is MemberDeclarationSyntax member
        && member.AttributeLists.SelectMany(static list => list.Attributes).Any(static attribute => attribute.Name.GetLastToken().ValueText.StartsWith("Precision", StringComparison.Ordinal));

    private static bool CutsDigits(SyntaxNode node, RuleContext context) => context.References("Microsoft.EntityFrameworkCore.SqlServerDbContextOptionsExtensions")
        && !context.References("Microsoft.EntityFrameworkCore.NpgsqlDbContextOptionsBuilderExtensions")
        && !EfNames.IsGenerated(node);
}
