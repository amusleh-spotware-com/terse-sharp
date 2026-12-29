using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class StaticState
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ImmutableData, [SyntaxKind.FieldDeclaration, SyntaxKind.PropertyDeclaration], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context) => node switch
    {
        FieldDeclarationSyntax field when IsShared(field) && !field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) =>
            [.. field.Declaration.Variables.Select(static variable => Hit("field", variable.Identifier.ValueText, "a static readonly field") with { At = variable })],
        PropertyDeclarationSyntax property when IsShared(property) && SettableProperties.HasSetter(property) =>
            [Hit("property", property.Identifier.ValueText, "a static get-only property")],
        _ => [],
    };

    private static bool IsShared(MemberDeclarationSyntax member) =>
        member.AttributeLists.Count is 0 && member.Modifiers.Any(SyntaxKind.StaticKeyword) && !member.Modifiers.Any(SyntaxKind.AbstractKeyword);

    private static RuleHit Hit(string kind, string name, string settled) =>
        new("static " + kind + " " + name + " can change while the program runs", settled + ", or an object that is passed in");
}
