using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal enum CreatedFate
{
    Elsewhere,
    Dropped,
    Step,
    Local,
    Using,
}

internal static class LifetimeFates
{
    public static CreatedFate FateOf(ExpressionSyntax created)
    {
        var whole = LifetimeScope.Whole(created);

        return LifetimeUses.Member(whole) is { } member ? Stepped(member) : Held(whole.Parent);
    }

    public static bool IsAbandoned(ExpressionSyntax created, RuleContext context) => FateOf(created) switch
    {
        CreatedFate.Step => created is InvocationExpressionSyntax || !HandsBack(LifetimeScope.Whole(created), context),
        CreatedFate.Local => LifetimeLocal.Holding(created) is { } local && IsLeft(local, context),
        _ => false,
    };

    private static CreatedFate Stepped(SimpleNameSyntax member) =>
        LifetimeUses.Called(member) is LifetimeUse.Release ? CreatedFate.Elsewhere : CreatedFate.Step;

    private static CreatedFate Held(SyntaxNode? parent) => parent switch
    {
        ExpressionStatementSyntax => CreatedFate.Dropped,
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" }, Parent: ExpressionStatementSyntax } => CreatedFate.Dropped,
        UsingStatementSyntax => CreatedFate.Using,
        EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax { Parent: var statement } } } => Declared(statement),
        _ => CreatedFate.Elsewhere,
    };

    private static CreatedFate Declared(SyntaxNode? statement) => statement switch
    {
        UsingStatementSyntax => CreatedFate.Using,
        LocalDeclarationStatementSyntax local when local.UsingKeyword.IsKind(SyntaxKind.UsingKeyword) => CreatedFate.Using,
        LocalDeclarationStatementSyntax => CreatedFate.Local,
        _ => CreatedFate.Elsewhere,
    };

    private static bool IsLeft(LifetimeLocal local, RuleContext context) =>
        !local.IsCaptured
        && !LifetimeValues.HandsOutTask(local.Block, context)
        && local.References.All(reference => IsOnlyRead(reference, context));

    private static bool IsOnlyRead(IdentifierNameSyntax reference, RuleContext context) =>
        LifetimeUses.Classify(reference) is LifetimeUse.Look && !CarriesOut(LifetimeScope.Whole(reference), context);

    private static bool CarriesOut(ExpressionSyntax whole, RuleContext context)
    {
        if (context.Model is null || LifetimeUses.Member(whole) is null)
            return false;

        var outer = LifetimeValues.Outer(whole);

        return HandsBack(whole, context) || (LifetimeValues.IsLeaving(outer) && !LifetimeValues.IsPlain(context.TypeOf(outer)));
    }

    private static bool HandsBack(ExpressionSyntax whole, RuleContext context) =>
        LifetimeUses.Member(whole) is { } member
        && context.SymbolOf(member) is IMethodSymbol method
        && LifetimeValues.ReturnsItself(context.TypeOf(whole), method);
}
