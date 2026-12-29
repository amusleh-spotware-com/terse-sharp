using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal static class BlazorRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Blazor, [SyntaxKind.IdentifierName], BackgroundRenders.Judge),
        new(PolicyRule.Blazor, [SyntaxKind.IdentifierName], RenderLoops.Judge),
        new(PolicyRule.Blazor, [SyntaxKind.MethodDeclaration], ComponentContracts.Disposal),
        new(PolicyRule.Blazor, [SyntaxKind.Attribute], ComponentContracts.Authorization),
        new(PolicyRule.Blazor, [SyntaxKind.InvocationExpression], RenderKeys.Judge),
        new(PolicyRule.Blazor, [SyntaxKind.InvocationExpression], SwallowedRedirects.Judge),
        new(PolicyRule.Blazor, [SyntaxKind.InvocationExpression], EarlyScriptCalls.Judge),
        new(PolicyRule.Blazor, [SyntaxKind.PropertyDeclaration], ComponentProperties.Judge),
        new(PolicyRule.Blazor, [.. ParameterWrites.Kinds], ParameterWrites.Judge),
        new(PolicyRule.Blazor, [SyntaxKind.CastExpression, SyntaxKind.ObjectCreationExpression], RawMarkup.Judge),
        new(PolicyRule.Blazor, [SyntaxKind.ForStatement], LoopCounters.Judge),
    ];
}
