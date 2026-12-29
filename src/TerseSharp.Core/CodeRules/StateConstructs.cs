using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StateConstructs
{
    private static readonly FrozenSet<string> Layouts = new[] { "StructLayout", "InlineArray" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> PerThread = new[] { "ThreadStatic" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> Bound =
        new[] { "Parameter", "CascadingParameter", "SupplyParameterFromQuery", "SupplyParameterFromForm" }.ToFrozenSet(StringComparer.Ordinal);

    public static ImmutableArray<ConstructShape> Shapes { get; } =
    [
        ConstructShape.Plain("publicField", [SyntaxKind.FieldDeclaration], PublicField),
        ConstructShape.Plain("staticMutableField", [SyntaxKind.FieldDeclaration], StaticField),
        new("publicSetter", [SyntaxKind.PropertyDeclaration], PublicSetter),
    ];

    private static ImmutableArray<RuleHit> PublicField(SyntaxNode node)
    {
        if (Mutable(node, SyntaxKind.PublicKeyword) is not { } field || IsLaidOut(field))
            return [];

        return [.. field.Declaration.Variables.Select(variable => new RuleHit(variable.Identifier.ValueText + " is a public field that any code can change", "make it a property: public " + Static(field) + field.Declaration.Type + " " + variable.Identifier.ValueText + " { get; private set; }") { At = variable })];
    }

    private static ImmutableArray<RuleHit> StaticField(SyntaxNode node)
    {
        if (Mutable(node, SyntaxKind.StaticKeyword) is not { } field || ForcedMember.Carries(field, PerThread))
            return [];

        return [.. field.Declaration.Variables.Select(static variable => new RuleHit(variable.Identifier.ValueText + " is static and can be reassigned", "make it static readonly, or keep the state in an object you pass in") { At = variable })];
    }

    private static ImmutableArray<RuleHit> PublicSetter(SyntaxNode node, RuleContext context)
    {
        if (node is not PropertyDeclarationSyntax property || !ForcedMember.IsPublic(property) || SetterOf(property) is not { } setter)
            return [];

        if (IsFrameworkSet(property, setter) || ForcedMember.IsDictated(property, context))
            return [];

        return [new(property.Identifier.ValueText + " has a public setter", FixOf(property, context)) { At = setter }];
    }

    private static string FixOf(PropertyDeclarationSyntax property, RuleContext context) =>
        !property.Modifiers.Any(SyntaxKind.StaticKeyword) && context.Compiles(LanguageFeature.InitAccessor)
            ? "write init instead of set, or a private set with a method that names the change"
            : "write a private set with a method that names the change";

    private static AccessorDeclarationSyntax? SetterOf(PropertyDeclarationSyntax property) =>
        property.AccessorList?.Accessors.FirstOrDefault(static accessor => accessor.IsKind(SyntaxKind.SetAccessorDeclaration) && accessor.Modifiers.Count is 0);

    private static bool IsFrameworkSet(PropertyDeclarationSyntax property, AccessorDeclarationSyntax setter) =>
        ForcedMember.Carries(property, Bound)
        || setter.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(static call => CallSyntax.NameOf(call.Expression) is "SetValue");

    private static FieldDeclarationSyntax? Mutable(SyntaxNode node, SyntaxKind modifier) =>
        node is FieldDeclarationSyntax field && field.Modifiers.Any(modifier) && !IsFixed(field) ? field : null;

    private static bool IsFixed(FieldDeclarationSyntax field) =>
        field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || field.Modifiers.Any(SyntaxKind.ConstKeyword) || field.Modifiers.Any(SyntaxKind.FixedKeyword);

    private static bool IsLaidOut(FieldDeclarationSyntax field) =>
        field.Parent is TypeDeclarationSyntax owner && ForcedMember.Carries(owner, Layouts);

    private static string Static(FieldDeclarationSyntax field) => field.Modifiers.Any(SyntaxKind.StaticKeyword) ? "static " : "";
}
