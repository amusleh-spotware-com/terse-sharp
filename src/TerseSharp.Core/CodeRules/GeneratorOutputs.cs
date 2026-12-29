using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class GeneratorOutputs
{
    private const string PostInitialization = "Microsoft.CodeAnalysis.IncrementalGeneratorPostInitializationContext";

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.SourceGenerator, [SyntaxKind.InvocationExpression], Added)];

    private static ImmutableArray<RuleHit> Added(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var hint }, { Expression: var text }] } call || CallSyntax.NameOf(call.Expression) is not "AddSource")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        var owner = context.SymbolOf(call)?.ContainingType;

        if (RuleGuards.IsNamed(owner, PostInitialization))
            return Marker(text, context);

        return RuleGuards.IsNamed(owner, "Microsoft.CodeAnalysis.SourceProductionContext") ? HintNames.Judge(call, hint, context) : [];
    }

    private static ImmutableArray<RuleHit> Marker(ExpressionSyntax text, RuleContext context)
    {
        if (context.ConstantOf(TextOf(text)).Value is not string source || !context.Resolves(PostInitialization, "AddEmbeddedAttributeDefinition"))
            return [];

        var marker = CSharpSyntaxTree.ParseText(source, cancellationToken: context.Token)
            .GetRoot(context.Token)
            .DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .FirstOrDefault(IsShared);

        return marker is null
            ? []
            : [new("adds " + marker.Identifier.ValueText + " without [Embedded], so it exists twice where one project sees the internals of another", "call AddEmbeddedAttributeDefinition() and put [global::Microsoft.CodeAnalysis.EmbeddedAttribute] above the class")];
    }

    private static ExpressionSyntax TextOf(ExpressionSyntax text) =>
        text is InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var inner }, ..] } call && CallSyntax.NameOf(call.Expression) is "From"
            ? inner
            : text;

    private static bool IsShared(ClassDeclarationSyntax type) =>
        type.Identifier.ValueText.EndsWith("Attribute", StringComparison.Ordinal)
        && !type.Modifiers.Any(SyntaxKind.PublicKeyword)
        && !IsEmbedded(type);

    private static bool IsEmbedded(ClassDeclarationSyntax type) =>
        type.Identifier.ValueText is "EmbeddedAttribute"
        || type.AttributeLists.SelectMany(static list => list.Attributes).Any(static attribute => attribute.Name.GetLastToken().ValueText is "Embedded" or "EmbeddedAttribute");
}
