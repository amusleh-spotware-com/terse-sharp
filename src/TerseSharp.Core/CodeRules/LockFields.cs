using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LockFields
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.LifetimeAndLocks, [SyntaxKind.FieldDeclaration], Declared)];

    private static ImmutableArray<RuleHit> Declared(SyntaxNode node, RuleContext context) =>
        node is FieldDeclarationSyntax { Declaration.Variables: [var variable, ..] } field
            ? [.. Spin(field, variable, context), .. PerThread(field, variable, context), .. Gate(field, variable, context)]
            : [];

    private static ImmutableArray<RuleHit> Spin(FieldDeclarationSyntax field, VariableDeclaratorSyntax variable, RuleContext context)
    {
        if (!field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || LifetimeScope.TypeName(field.Declaration.Type) is not "SpinLock")
            return [];

        if (context.Model is not null && !RuleGuards.IsNamed(context.TypeOf(field.Declaration.Type), "System.Threading.SpinLock"))
            return [];

        return [new("the readonly SpinLock " + variable.Identifier + " is copied on every call, so it never locks", "drop readonly") { At = variable }];
    }

    private static ImmutableArray<RuleHit> PerThread(FieldDeclarationSyntax field, VariableDeclaratorSyntax variable, RuleContext context)
    {
        if (!field.AttributeLists.SelectMany(static list => list.Attributes).Any(attribute => IsThreadStatic(attribute, context)))
            return [];

        return (field.Modifiers.Any(SyntaxKind.StaticKeyword), variable.Initializer?.Value) switch
        {
            (false, _) => [new("[ThreadStatic] does nothing on the instance field " + variable.Identifier, "make it static, or use ThreadLocal<" + field.Declaration.Type + ">") { At = variable }],
            (true, { } value) when value.ToString() is not ("null" or "default" or "0" or "false") => [new("the initializer of [ThreadStatic] " + variable.Identifier + " runs on the first thread only", "use ThreadLocal<" + field.Declaration.Type + ">(() => " + RuleGuards.Shown(value) + ")") { At = variable }],
            _ => [],
        };
    }

    private static bool IsThreadStatic(AttributeSyntax attribute, RuleContext context) =>
        LifetimeScope.TypeName(attribute.Name) is "ThreadStatic" or "ThreadStaticAttribute"
        && (context.Model is null || RuleGuards.IsNamed(context.SymbolOf(attribute)?.ContainingType, "System.ThreadStaticAttribute"));

    private static ImmutableArray<RuleHit> Gate(FieldDeclarationSyntax field, VariableDeclaratorSyntax variable, RuleContext context)
    {
        if (field.Declaration.Type is not PredefinedTypeSyntax { Keyword.RawKind: (int)SyntaxKind.ObjectKeyword } || variable.Initializer?.Value is not BaseObjectCreationExpressionSyntax || !LifetimeScope.IsPrivate(field))
            return [];

        if (context.Model is not null && !(context.Compiles(LanguageFeature.LockType) && IsOnlyLocked(field, variable.Identifier.ValueText, context)))
            return [];

        return [new("the object " + variable.Identifier + " is used only in lock", (field.Modifiers + " System.Threading.Lock " + variable.Identifier + " = new()").Trim()) { At = variable, Advisory = true }];
    }

    private static bool IsOnlyLocked(FieldDeclarationSyntax field, string name, RuleContext context) =>
        LifetimeScope.Owner(field) is { } owner
        && LifetimeScope.Named(LifetimeScope.Parts(owner, context), name).ToArray() is { Length: > 0 } uses
        && uses.All(IsLockTarget);

    private static bool IsLockTarget(IdentifierNameSyntax use) =>
        LifetimeScope.Whole(use).Parent is LockStatementSyntax statement && !statement.DescendantNodes().OfType<YieldStatementSyntax>().Any();
}
