using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ExtensionMethodForms
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ModernApi, [SyntaxKind.MethodDeclaration], Older),
    ];

    private static ImmutableArray<RuleHit> Older(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax { ParameterList.Parameters: [var receiver, ..] } method || !receiver.Modifiers.Any(SyntaxKind.ThisKeyword))
            return [];

        if (IsForced(method) || !KeepsTypeArguments(method, receiver))
            return [];

        if (context.Model is not null && !context.CompilesOrSkips(PolicyRule.ModernApi, LanguageFeature.ExtensionMember))
            return [];

        return [new(method.Identifier.ValueText + " is an extension method in the older this form", Block(method, receiver) + " { " + Member(method) + " }") { Advisory = true }];
    }

    private static bool IsForced(MethodDeclarationSyntax method) =>
        method.Modifiers.Any(SyntaxKind.PartialKeyword) || method.Modifiers.Any(SyntaxKind.ExternKeyword);

    private static bool KeepsTypeArguments(MethodDeclarationSyntax method, ParameterSyntax receiver) => method.TypeParameterList?.Parameters switch
    {
        null => true,
        [var only] => receiver.Type is { } type && ExceptionSyntax.Mentions(type, only.Identifier.ValueText),
        _ => false,
    };

    private static string Block(MethodDeclarationSyntax method, ParameterSyntax receiver)
    {
        var plain = receiver.WithModifiers(receiver.Modifiers.Remove(receiver.Modifiers.First(static modifier => modifier.IsKind(SyntaxKind.ThisKeyword))));
        var constraints = string.Concat(method.ConstraintClauses.Select(static clause => " " + RuleGuards.Shown(clause)));

        return "extension" + method.TypeParameterList + "(" + RuleGuards.Shown(plain) + ")" + constraints;
    }

    private static string Member(MethodDeclarationSyntax method)
    {
        var modifiers = method.Modifiers.Where(static modifier => !modifier.IsKind(SyntaxKind.StaticKeyword)).Select(static modifier => modifier.ValueText + " ");
        var parameters = method.ParameterList.Parameters.Skip(1).Select(static parameter => RuleGuards.Shown(parameter));

        return string.Concat(modifiers) + RuleGuards.Shown(method.ReturnType) + " " + method.Identifier.ValueText + "(" + string.Join(", ", parameters) + ") => ...;";
    }
}
