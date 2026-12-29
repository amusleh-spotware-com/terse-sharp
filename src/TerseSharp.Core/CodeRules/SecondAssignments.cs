using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SecondAssignments
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.FunctionalCore, [SyntaxKind.LocalDeclarationStatement], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context) =>
        node is LocalDeclarationStatementSyntax { Parent: { } scope, Declaration: { Type: not RefTypeSyntax } declaration }
            ? [.. declaration.Variables.Select(variable => Repeated(variable, scope, context)).OfType<RuleHit>()]
            : [];

    private static RuleHit? Repeated(VariableDeclaratorSyntax variable, SyntaxNode scope, RuleContext context)
    {
        var name = variable.Identifier.ValueText;
        var writes = scope.DescendantNodes().Where(node => NameWrites.IsNamed(NameWrites.TargetOf(node), name)).ToArray();
        var second = writes.ElementAtOrDefault(variable.Initializer is null ? 1 : 0);

        if (second is null || writes.Any(write => Between(write, scope).Any(IsNeeded)) || IsShared(scope, name))
            return null;

        return new("assigns the local " + name + " in more than one place", Fix(second, scope, name, context)) { At = second };
    }

    private static IEnumerable<SyntaxNode> Between(SyntaxNode write, SyntaxNode scope) => write.Ancestors().TakeWhile(ancestor => ancestor != scope);

    private static bool IsNeeded(SyntaxNode ancestor) =>
        NameWrites.IsLoop(ancestor) || ancestor is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or TryStatementSyntax;

    private static bool IsShared(SyntaxNode scope, string name) => scope.DescendantNodes().Any(node =>
        NameWrites.IsNamed(NameWrites.HandedBy(node), name)
        || (NameWrites.TargetOf(node) is TupleExpressionSyntax tuple && tuple.Arguments.Any(argument => NameWrites.IsNamed(argument.Expression, name))));

    private static bool IsDerived(SyntaxNode write, string name) =>
        write is not AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } simple
        || LifetimeScope.Named([simple.Right], name).Any();

    private static string Fix(SyntaxNode second, SyntaxNode scope, string name, RuleContext context)
    {
        if (IsDerived(second, name) || !Between(second, scope).Any(static ancestor => ancestor is IfStatementSyntax or SwitchStatementSyntax))
            return "give the new value its own name: var next = " + NewValue.Text(second, name);

        return "compute " + name + " once, in a conditional" + (context.Compiles(LanguageFeature.SwitchExpression) ? " or a switch expression" : " or a method that returns it");
    }
}
