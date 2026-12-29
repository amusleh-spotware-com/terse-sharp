using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UndisposedFields
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.Undisposed, [SyntaxKind.FieldDeclaration], Declared)];

    public static bool IsOwned(LifetimeField field, RuleContext context) =>
        field.Values.ToArray() is { Length: > 0 } values
        && values.All(value => value.SyntaxTree == context.Model?.SyntaxTree && UndisposedTypes.Matters(value, context));

    private static ImmutableArray<RuleHit> Declared(SyntaxNode node, RuleContext context)
    {
        if (node is not FieldDeclarationSyntax { Declaration.Variables: [var variable] } field || !IsOwnField(field) || LifetimeScope.Owner(field) is not { } owner)
            return [];

        if (context.Model is null)
            return owner.Modifiers.Any(SyntaxKind.PartialKeyword) || Ending([owner]) is not null ? LifetimeScope.Candidate : [];

        return Ending(LifetimeScope.Parts(owner, context)) is { } ending && IsSkipped(LifetimeField.Reading(variable, owner, context), context)
            ? [new(ending + " never disposes " + variable.Identifier, "dispose " + variable.Identifier + " in " + ending) { At = variable }]
            : [];
    }

    private static bool IsOwnField(FieldDeclarationSyntax field) =>
        LifetimeScope.IsPrivate(field) && !field.Modifiers.Any(SyntaxKind.StaticKeyword) && field.Declaration.Type is not PredefinedTypeSyntax;

    private static bool IsSkipped(LifetimeField field, RuleContext context) => field.IsLeftOpen && IsOwned(field, context);

    private static string? Ending(ImmutableArray<SyntaxNode> parts) => parts
        .SelectMany(static part => part.ChildNodes())
        .OfType<MethodDeclarationSyntax>()
        .Select(static method => method.Identifier.ValueText)
        .FirstOrDefault(static name => name is "Dispose" or "DisposeAsync");
}
