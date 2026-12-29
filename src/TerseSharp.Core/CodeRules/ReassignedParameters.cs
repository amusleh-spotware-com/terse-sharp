using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ReassignedParameters
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ImmutableData, [SyntaxKind.Parameter], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not ParameterSyntax parameter || ParameterScope.Body(parameter) is not { } scope)
            return [];

        if (scope.DescendantNodes().FirstOrDefault(write => ParameterScope.Names(NameWrites.TargetOf(write), parameter, context)) is not { } first)
            return [];

        var name = parameter.Identifier.ValueText;
        var inLoop = first.Ancestors().TakeWhile(ancestor => ancestor != scope).Any(NameWrites.IsLoop);

        return
        [
            new(
                "assigns the parameter " + name,
                inLoop ? "start a local before the loop and change that: var current = " + name : "keep the new value in its own local: var next = " + NewValue.Text(first, name))
            {
                At = first,
            },
        ];
    }
}
