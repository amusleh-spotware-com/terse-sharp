using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UndisposedReplacements
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.Undisposed, [SyntaxKind.SimpleAssignmentExpression], Replaced)];

    private static ImmutableArray<RuleHit> Replaced(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Parent: ExpressionStatementSyntax } replaced || FieldName(replaced.Left) is not { } use || Measured(replaced.Right, use) is not { } measured)
            return [];

        if (!IsLive(use) || (context.Model is not null && !IsLost(use, context)))
            return [];

        return [new(measured, "call " + use + "?.Dispose() first")];
    }

    private static IdentifierNameSyntax? FieldName(ExpressionSyntax target) => target switch
    {
        IdentifierNameSyntax name => name,
        MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax name } => name,
        _ => null,
    };

    private static string? Measured(ExpressionSyntax value, IdentifierNameSyntax use) => value switch
    {
        BaseObjectCreationExpressionSyntax => "replaces " + use + " without disposing the old one",
        PostfixUnaryExpressionSyntax forgiven => Measured(forgiven.Operand, use),
        LiteralExpressionSyntax { RawKind: (int)SyntaxKind.NullLiteralExpression } => "clears " + use + " without disposing it",
        _ => null,
    };

    private static bool IsLive(IdentifierNameSyntax use) =>
        LifetimeScope.Function(use) is { } function and not ConstructorDeclarationSyntax && IsCalledOnly(Others(function, use), use);

    private static bool IsCalledOnly(ImmutableArray<IdentifierNameSyntax> others, IdentifierNameSyntax use) =>
        others.All(static other => LifetimeUses.Classify(other) is LifetimeUse.Look) && others.Any(other => IsCalledBefore(other, use));

    private static ImmutableArray<IdentifierNameSyntax> Others(SyntaxNode function, IdentifierNameSyntax use) =>
        [.. LifetimeScope.Named([function], use.Identifier.ValueText).Where(other => other != use && !LifetimeUses.IsMemberName(other))];

    private static bool IsCalledBefore(IdentifierNameSyntax other, IdentifierNameSyntax use) =>
        other.SpanStart < use.SpanStart
        && LifetimeUses.Member(LifetimeScope.Whole(other)) is not null
        && LifetimeScope.Function(other) == LifetimeScope.Function(use);

    private static bool IsLost(IdentifierNameSyntax use, RuleContext context) =>
        FieldOf(use, context) is { } field && UndisposedFields.IsOwned(field, context) && !CallsRelease(use, field);

    private static LifetimeField? FieldOf(IdentifierNameSyntax use, RuleContext context) =>
        context.SymbolOf(use) is IFieldSymbol { IsStatic: false, DeclaredAccessibility: Accessibility.Private, DeclaringSyntaxReferences: [var reference] }
        && reference.GetSyntax(context.Token) is VariableDeclaratorSyntax declared
        && LifetimeScope.Owner(use) is { } owner
            ? LifetimeField.Reading(declared, owner, context)
            : null;

    private static bool CallsRelease(IdentifierNameSyntax use, LifetimeField field)
    {
        var releasing = field.Uses
            .Where(static other => LifetimeField.Assigned(other) is null && LifetimeUses.Classify(other) is not LifetimeUse.Look)
            .Select(static other => other.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault()?.Identifier.ValueText)
            .ToHashSet(StringComparer.Ordinal);

        return LifetimeScope.Function(use) is { } function && function
            .DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Any(call => FieldName(call.Expression) is { } method && releasing.Contains(method.Identifier.ValueText));
    }
}
