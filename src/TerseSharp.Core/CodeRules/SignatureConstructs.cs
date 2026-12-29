using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class SignatureConstructs
{
    private const string AsyncSuffix = "Async";

    public static ImmutableArray<ConstructShape> Shapes { get; } =
    [
        new("tupleReturn", [SyntaxKind.MethodDeclaration], Tuple),
        new(
            "memberHiding",
            [
                SyntaxKind.MethodDeclaration, SyntaxKind.PropertyDeclaration, SyntaxKind.IndexerDeclaration, SyntaxKind.FieldDeclaration,
                SyntaxKind.EventFieldDeclaration, SyntaxKind.EventDeclaration, SyntaxKind.ClassDeclaration, SyntaxKind.StructDeclaration,
                SyntaxKind.RecordDeclaration, SyntaxKind.RecordStructDeclaration, SyntaxKind.EnumDeclaration, SyntaxKind.DelegateDeclaration,
            ],
            Hiding),
    ];

    private static ImmutableArray<RuleHit> Tuple(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax method || !ForcedMember.IsPublic(method) || TupleOf(method.ReturnType) is not { } tuple)
            return [];

        return ForcedMember.IsDictated(method, context)
            ? []
            : [new(method.Identifier.ValueText + " returns a tuple", FixOf(method.Identifier.ValueText, tuple, context))];
    }

    private static TupleTypeSyntax? TupleOf(TypeSyntax type) => type switch
    {
        TupleTypeSyntax tuple => tuple,
        NullableTypeSyntax nullable => TupleOf(nullable.ElementType),
        GenericNameSyntax { Identifier.ValueText: "Task" or "ValueTask", TypeArgumentList.Arguments: [var awaited] } => TupleOf(awaited),
        _ => null,
    };

    private static string FixOf(string method, TupleTypeSyntax tuple, RuleContext context)
    {
        var name = method.EndsWith(AsyncSuffix, StringComparison.Ordinal) ? method[..^AsyncSuffix.Length] : method;
        var members = string.Join(", ", tuple.Elements.Select(static (element, index) => element.Type + " " + NameOf(element, index)));

        return context.Compiles(LanguageFeature.RecordStruct)
            ? "return a readonly record struct " + name + "Result(" + members + ")"
            : "return a small type with the members " + members;
    }

    private static string NameOf(TupleElementSyntax element, int index) => element.Identifier.ValueText is { Length: > 0 } name
        ? char.ToUpperInvariant(name[0]) + name[1..]
        : "Item" + (index + 1).ToString(CultureInfo.InvariantCulture);

    private static ImmutableArray<RuleHit> Hiding(SyntaxNode node, RuleContext context)
    {
        if (node is not MemberDeclarationSyntax { Parent: not InterfaceDeclarationSyntax } member || !member.Modifiers.Any(SyntaxKind.NewKeyword))
            return [];

        return ForcedMember.IsDictated(member, context)
            ? []
            : [new("hides an inherited member with new", "give it another name, or make the inherited member virtual and override it")];
    }
}
