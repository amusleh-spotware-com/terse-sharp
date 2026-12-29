using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ExceptionSyntax
{
    public const string Root = "System.Exception";

    public static ImmutableArray<RuleHit> Candidate { get; } = [new("", "")];

    public static IEnumerable<SyntaxNode> Within(SyntaxNode scope) =>
        scope.DescendantNodes(static node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax));

    public static IEnumerable<SyntaxNode> Around(SyntaxNode node) =>
        node.Ancestors().TakeWhile(static ancestor => ancestor is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax));

    public static IEnumerable<TryStatementSyntax> Guarding(SyntaxNode node) =>
        Around(node).OfType<TryStatementSyntax>().Where(guard => guard.Block.Span.Contains(node.Span));

    public static bool CatchesAll(CatchClauseSyntax clause, RuleContext context) =>
        clause.Declaration is not { } declared || Names(declared.Type, Root, context);

    public static bool Names(TypeSyntax type, string fullName, RuleContext context) => context.Model is null
        ? fullName.AsSpan(fullName.LastIndexOf('.') + 1).SequenceEqual(type.GetLastToken().ValueText)
        : RuleGuards.IsNamed(context.TypeOf(type), fullName);

    public static bool Throws(CatchClauseSyntax clause) =>
        Within(clause.Block).Any(static node => node is ThrowStatementSyntax or ThrowExpressionSyntax);

    public static bool Mentions(SyntaxNode scope, string name) =>
        scope.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(found => string.Equals(found.Identifier.ValueText, name, StringComparison.Ordinal));

    public static BaseObjectCreationExpressionSyntax? Created(SyntaxNode thrown) => thrown switch
    {
        ThrowStatementSyntax { Expression: BaseObjectCreationExpressionSyntax created } => created,
        ThrowExpressionSyntax { Expression: BaseObjectCreationExpressionSyntax created } => created,
        _ => null,
    };

    public static bool IsKindOf(ITypeSymbol? type, ITypeSymbol target)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, target))
                return true;
        }

        return false;
    }

    public static string Called(InvocationExpressionSyntax call) => call.Expression switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        SimpleNameSyntax name => name.Identifier.ValueText,
        _ => "",
    };
}
