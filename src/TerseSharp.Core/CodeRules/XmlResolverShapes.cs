using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class XmlResolverShapes
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.SimpleAssignmentExpression], Resolved),
    ];

    private static ImmutableArray<RuleHit> Resolved(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Right: ObjectCreationExpressionSyntax resolver } assignment || CallSyntax.NameOf(assignment.Left) is not "XmlResolver" || CreatedTypes.NameOf(resolver) is not "XmlUrlResolver")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(assignment.Left) is IPropertySymbol { ContainingType: { } owner } && ReadsDtd(owner, assignment)
            ? [new(owner.Name + " reads a DTD and opens the files and addresses it names", "set XmlResolver = null, or DtdProcessing = DtdProcessing.Prohibit where the document needs no DTD")]
            : [];
    }

    private static bool ReadsDtd(INamedTypeSymbol owner, AssignmentExpressionSyntax resolver) => RuleGuards.FullName(owner) switch
    {
        "System.Xml.XmlDocument" => true,
        "System.Xml.XmlTextReader" => !Siblings(resolver).Any(static assignment => Sets(assignment, "Prohibit") || Sets(assignment, "Ignore")),
        "System.Xml.XmlReaderSettings" => Siblings(resolver).Any(static assignment => Sets(assignment, "Parse")),
        _ => false,
    };

    private static IEnumerable<AssignmentExpressionSyntax> Siblings(AssignmentExpressionSyntax resolver) => resolver.Parent is InitializerExpressionSyntax initializer
        ? initializer.Expressions.OfType<AssignmentExpressionSyntax>()
        : ValueShapes.MemberOf(resolver).DescendantNodes().OfType<AssignmentExpressionSyntax>().Where(assignment => SharesReceiver(assignment.Left, resolver.Left));

    private static bool SharesReceiver(ExpressionSyntax left, ExpressionSyntax right) =>
        left is MemberAccessExpressionSyntax first && right is MemberAccessExpressionSyntax second && OperandSyntax.AreSame(first.Expression, second.Expression);

    private static bool Sets(AssignmentExpressionSyntax assignment, string mode) =>
        CallSyntax.NameOf(assignment.Left) is "DtdProcessing" && CallSyntax.NameOf(assignment.Right).Equals(mode, StringComparison.Ordinal);
}
