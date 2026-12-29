using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnsizedListShape
{
    public static CodeRule Rule { get; } = new(PolicyRule.PerCallFactory, [SyntaxKind.LocalDeclarationStatement], Judge);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not LocalDeclarationStatementSyntax { Declaration.Variables: [{ Initializer.Value: var value } list] } declaration || !IsEmpty(value) || FillerOf(declaration, list) is not { } loop)
            return [];

        if (context.Model is not { } model)
            return [CallSyntax.Candidate];

        if (context.DeclaredBy(list) is not ILocalSymbol { Type: var type } || !RuleGuards.IsNamed(type, "System.Collections.Generic.List`1") || CountedSource.SizeOf(context.TypeOf(loop.Expression)) is not { } size)
            return [];

        var count = RuleGuards.Shown(loop.Expression) + "." + size;

        return [new("grows " + list.Identifier.ValueText + " step by step although " + count + " is known", Sized(type.ToMinimalDisplayString(model, node.SpanStart), list.Identifier.ValueText, count, context))];
    }

    private static string Sized(string type, string name, string count, RuleContext context) => context.Compiles(LanguageFeature.CollectionArguments)
        ? type + " " + name + " = [with(" + count + ")]"
        : "var " + name + " = new " + type + "(" + count + ")";

    private static bool IsEmpty(ExpressionSyntax value) => value is BaseObjectCreationExpressionSyntax { Initializer: null, ArgumentList: null or { Arguments: [] } } or CollectionExpressionSyntax { Elements: [] };

    private static ForEachStatementSyntax? FillerOf(LocalDeclarationStatementSyntax declaration, VariableDeclaratorSyntax list) => declaration.Parent is BlockSyntax block
        && block.Statements.SkipWhile(statement => statement != declaration).Skip(1).FirstOrDefault(statement => Mentions(statement, list) > 0) is ForEachStatementSyntax loop
        && AddsEachItem(loop, list)
            ? loop
            : null;

    private static bool AddsEachItem(ForEachStatementSyntax loop, VariableDeclaratorSyntax list) =>
        RuleGuards.IsRepeatable(loop.Expression) && HasOneAdd(loop, list) && !loop.Statement.DescendantNodesAndSelf().Any(IsJump);

    private static bool HasOneAdd(ForEachStatementSyntax loop, VariableDeclaratorSyntax list) =>
        Mentions(loop, list) is 1 && StatementsOf(loop.Statement).Any(statement => IsAdd(statement, list));

    private static SyntaxList<StatementSyntax> StatementsOf(StatementSyntax body) => body is BlockSyntax block ? block.Statements : [body];

    private static bool IsAdd(StatementSyntax statement, VariableDeclaratorSyntax list) =>
        statement is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Add", Expression: IdentifierNameSyntax } add } }
        && Mentions(add, list) is 1;

    private static bool IsJump(SyntaxNode node) => node is ContinueStatementSyntax or BreakStatementSyntax or ReturnStatementSyntax or GotoStatementSyntax or YieldStatementSyntax;

    private static int Mentions(SyntaxNode node, VariableDeclaratorSyntax list) => node.DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Count(name => string.Equals(name.Identifier.ValueText, list.Identifier.ValueText, StringComparison.Ordinal));
}
