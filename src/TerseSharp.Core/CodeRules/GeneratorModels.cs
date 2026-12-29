using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class GeneratorModels
{
    private const int Shown = 3;

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.SourceGenerator, [SyntaxKind.InvocationExpression], Output)];

    private static ImmutableArray<RuleHit> Output(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var source }, _] } call || !GeneratorApi.IsOutput(call))
            return [];

        if (HasComparer(call))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return GeneratorApi.ValueOf(context.TypeOf(source)) is { } value
            ? Reported([.. PipelineValue.Faults(value, isCombined: false).Distinct().Take(Shown)])
            : [];
    }

    private static ImmutableArray<RuleHit> Reported(PipelineFault[] faults) => faults is []
        ? []
        :
        [
            new(
                "the output takes " + string.Join(", ", faults.Select(static fault => fault.Name + " (" + fault.Kind.Name + ")")) + ", which compares unequal after an edit that did not touch it",
                string.Join("; ", faults.Select(static fault => fault.Kind.Fix).Distinct(StringComparer.Ordinal))),
        ];

    private static bool HasComparer(InvocationExpressionSyntax call) => call.FirstAncestorOrSelf<TypeDeclarationSyntax>()?
        .DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Any(static name => name.Identifier.ValueText is "WithComparer") is true;
}
