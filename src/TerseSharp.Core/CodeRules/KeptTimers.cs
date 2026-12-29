using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class KeptTimers
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.KeptAlive, [SyntaxKind.FieldDeclaration], Declared)];

    private static ImmutableArray<RuleHit> Declared(SyntaxNode node, RuleContext context)
    {
        if (node is not FieldDeclarationSyntax { Declaration.Variables: [var variable] } declared || !IsTimer(declared) || LifetimeScope.Owner(declared) is not { } owner)
            return [];

        if (context.Model is not null && !IsLeftRunning(declared.Declaration.Type, LifetimeField.Reading(variable, owner, context), context))
            return [];

        return context.Model is not null && LifetimeOwners.IsApplicationLifetime(owner, context)
            ? []
            : [new("never disposes the timer " + variable.Identifier + ", which keeps this object alive", Fix(variable, owner, context)) { At = variable }];
    }

    private static bool IsTimer(FieldDeclarationSyntax field) =>
        LifetimeScope.TypeName(field.Declaration.Type) is "Timer" or "PeriodicTimer"
        && LifetimeScope.IsPrivate(field)
        && !field.Modifiers.Any(SyntaxKind.StaticKeyword);

    private static bool IsLeftRunning(TypeSyntax type, LifetimeField field, RuleContext context) =>
        field.IsLeftOpen && IsCreatedHere(field) && KeptTimerTicks.IsTicking(context.TypeOf(type), field, context);

    private static bool IsCreatedHere(LifetimeField field) =>
        field.Values.ToArray() is { Length: > 0 } values && values.All(IsNewAndOn);

    private static bool IsNewAndOn(ExpressionSyntax value) =>
        value is BaseObjectCreationExpressionSyntax
        && !value.DescendantNodes().Any(static node => node is AssignmentExpressionSyntax { Right.RawKind: (int)SyntaxKind.FalseLiteralExpression });

    private static string Fix(VariableDeclaratorSyntax variable, TypeDeclarationSyntax owner, RuleContext context) =>
        LifetimeOwners.IsDisposable(context.DeclaredBy(owner) as ITypeSymbol)
            ? "call " + variable.Identifier + ".Dispose() in Dispose"
            : "implement IDisposable and call " + variable.Identifier + ".Dispose() there";
}
