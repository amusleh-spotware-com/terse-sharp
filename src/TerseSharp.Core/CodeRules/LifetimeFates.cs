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
        CreatedFate.Step => !IsHandedOn(created, LifetimeScope.Whole(created), context),
        CreatedFate.Local => LifetimeLocal.Holding(created) is { } local && IsLeft(local, context),
        _ => false,
    };

    private static CreatedFate Stepped(SimpleNameSyntax member) =>
        LifetimeUses.Called(member) is LifetimeUse.Release ? CreatedFate.Elsewhere : CreatedFate.Step;

    private static CreatedFate Held(SyntaxNode? parent) => parent switch
    {
        { } step when DroppedCall.ValueOf(step) is not null => CreatedFate.Dropped,
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax { Identifier.ValueText: "_" }, Parent: { } step } when DroppedCall.ValueOf(step) is not null => CreatedFate.Dropped,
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

    private static bool IsHandedOn(ExpressionSyntax created, ExpressionSyntax whole, RuleContext context) =>
        LifetimeValues.LeavesWith(whole, context) || (created is not InvocationExpressionSyntax && HandsBack(whole, context));

    private static bool CarriesOut(ExpressionSyntax whole, RuleContext context) =>
        LifetimeUses.Member(whole) is not null && (HandsBack(whole, context) || LifetimeValues.LeavesWith(whole, context));

    private static bool HandsBack(ExpressionSyntax whole, RuleContext context) =>
        LifetimeUses.Member(whole) is { } member
        && context.SymbolOf(member) is IMethodSymbol method
        && LifetimeValues.ReturnsItself(context.TypeOf(whole), method);
}
