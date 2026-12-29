using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class GeneratorTypes
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.SourceGenerator, [SyntaxKind.ClassDeclaration], Declared)];

    private static ImmutableArray<RuleHit> Declared(SyntaxNode node, RuleContext context)
    {
        if (node is not ClassDeclarationSyntax type || !GeneratorApi.IsGenerator(type, context))
            return [];

        return context.Model is null
            ? [CallSyntax.Candidate]
            : [.. Unmarked(type, context), .. type.Members.SelectMany(static member => Kept(member))];
    }

    private static ImmutableArray<RuleHit> Unmarked(ClassDeclarationSyntax type, RuleContext context) =>
        type.BaseList is null || context.IsTest || !NeedsMarker(context.DeclaredBy(type))
            ? []
            : [new(type.Identifier.ValueText + " has no [Generator], so the compiler never runs it", "[Generator(LanguageNames.CSharp)] above class " + type.Identifier.ValueText)];

    private static bool NeedsMarker(ISymbol? type) =>
        type is { IsAbstract: false } && !type.GetAttributes().Any(static attribute => RuleGuards.IsNamed(attribute.AttributeClass, "Microsoft.CodeAnalysis.GeneratorAttribute"));

    private static ImmutableArray<RuleHit> Kept(MemberDeclarationSyntax member) => member switch
    {
        FieldDeclarationSyntax field when !IsFixed(field) => [.. field.Declaration.Variables.Select(static variable => Remembered(variable.Identifier, variable))],
        PropertyDeclarationSyntax property when IsSettable(property) => [Remembered(property.Identifier, property)],
        _ => [],
    };

    private static bool IsFixed(FieldDeclarationSyntax field) =>
        field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || field.Modifiers.Any(SyntaxKind.ConstKeyword);

    private static bool IsSettable(PropertyDeclarationSyntax property) =>
        property.AccessorList?.Accessors.Any(static accessor => accessor is { RawKind: (int)SyntaxKind.SetAccessorDeclaration, Body: null, ExpressionBody: null }) is true;

    private static RuleHit Remembered(SyntaxToken name, SyntaxNode at) => new(
        "the generator keeps " + name.ValueText + " from one run to the next",
        "pass the value through the pipeline, or make " + name.ValueText + " readonly when it never changes")
    { At = at };
}
