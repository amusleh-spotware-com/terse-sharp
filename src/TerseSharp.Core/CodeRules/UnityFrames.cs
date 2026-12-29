using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityFrames
{
    private static readonly FrozenSet<string> Frames = FrozenSet.Create(StringComparer.Ordinal, "Update", "LateUpdate", "FixedUpdate");

    public static string? NameAround(SyntaxNode node, RuleContext context)
    {
        if (AsyncScope.FunctionOf(node) is not MethodDeclarationSyntax { ParameterList.Parameters.Count: 0 } method || !Frames.Contains(method.Identifier.ValueText))
            return null;

        if (node.AncestorsAndSelf().TakeWhile(step => step != method).Any(IsOptional))
            return null;

        return context.Model is null || UnityTypes.IsBehaviour(UnityTypes.Owner(method, context)) ? method.Identifier.ValueText : null;
    }

    private static bool IsOptional(SyntaxNode step) => step.Parent switch
    {
        IfStatementSyntax test => step != test.Condition,
        ConditionalExpressionSyntax choice => step != choice.Condition,
        BinaryExpressionSyntax pair => step == pair.Right && pair.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression,
        AssignmentExpressionSyntax fallback => fallback.IsKind(SyntaxKind.CoalesceAssignmentExpression),
        BlockSyntax block => block.Statements.TakeWhile(earlier => earlier != step).Any(Leaves),
        SwitchSectionSyntax or SwitchExpressionArmSyntax or CatchClauseSyntax or ThrowStatementSyntax or ThrowExpressionSyntax => true,
        _ => false,
    };

    private static bool Leaves(StatementSyntax earlier) =>
        earlier.DescendantNodesAndSelf().Any(static step => step is ReturnStatementSyntax or ContinueStatementSyntax or BreakStatementSyntax);
}
