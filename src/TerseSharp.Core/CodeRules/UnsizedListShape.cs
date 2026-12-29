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
        if (node is not LocalDeclarationStatementSyntax { Declaration.Variables: [{ Initializer.Value: var value } list] } declaration || !IsEmpty(value) || ListFiller.After(declaration, list.Identifier.ValueText) is not { } loop)
            return [];

        if (context.Model is not { } model)
            return [CallSyntax.Candidate];

        if (context.DeclaredBy(list) is not ILocalSymbol { Type: var type } || !RuleGuards.IsNamed(type, "System.Collections.Generic.List`1") || CountedSource.SizeOf(context.TypeOf(loop.Expression)) is not { } size)
            return [];

        var count = RuleGuards.Shown(loop.Expression) + "." + size;

        return [new("grows " + list.Identifier.ValueText + " step by step although " + count + " is known", Sized(type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToMinimalDisplayString(model, node.SpanStart), list.Identifier.ValueText, count, context))];
    }

    private static string Sized(string type, string name, string count, RuleContext context) => context.Compiles(LanguageFeature.CollectionArguments)
        ? type + " " + name + " = [with(" + count + ")]"
        : "var " + name + " = new " + type + "(" + count + ")";

    private static bool IsEmpty(ExpressionSyntax value) => value is BaseObjectCreationExpressionSyntax { Initializer: null, ArgumentList: null or { Arguments: [] } } or CollectionExpressionSyntax { Elements: [] };
}
