using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class MutableStructs
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ImmutableData, [SyntaxKind.StructDeclaration, SyntaxKind.RecordStructDeclaration], Judge),
    ];

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not TypeDeclarationSyntax declared || declared.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || declared.Modifiers.Any(SyntaxKind.RefKeyword))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        if (context.DeclaredBy(declared) is not INamedTypeSymbol { IsReadOnly: false, IsRefLikeType: false } type || !IsFirst(type, declared))
            return [];

        return MustChange(type, declared, context) || !context.CompilesOrSkips(PolicyRule.ImmutableData, LanguageFeature.ReadOnlyStruct) ? [] : [Hit(type, declared, context)];
    }

    private static bool IsFirst(INamedTypeSymbol type, TypeDeclarationSyntax declared) =>
        type.DeclaringSyntaxReferences is [var first, ..] && first.SyntaxTree == declared.SyntaxTree && first.Span == declared.Span;

    private static bool MustChange(INamedTypeSymbol type, TypeDeclarationSyntax declared, RuleContext context) =>
        MutableByDesign.Covers(type, context)
        || type.GetMembers().Any(IsMovingPart)
        || ChangesItself(type, LifetimeScope.Parts(declared, context));

    private static bool ChangesItself(INamedTypeSymbol type, ImmutableArray<SyntaxNode> parts) =>
        parts.SelectMany(static part => part.DescendantNodes()).Any(static node => (NameWrites.TargetOf(node) ?? NameWrites.HandedBy(node)) is ThisExpressionSyntax)
        || MemberContracts.Changing(type).Any(member => parts.Any(part => NameWrites.ChangesMember(part, member.Name)));

    private static bool IsMovingPart(ISymbol member) => member switch
    {
        IFieldSymbol { IsFixedSizeBuffer: true } or IEventSymbol { IsStatic: false } or IMethodSymbol { Name: "MoveNext" } => true,
        IPropertySymbol { SetMethod.IsInitOnly: false } property => MemberContracts.NeedsSetter(property),
        _ => false,
    };

    private static RuleHit Hit(INamedTypeSymbol type, TypeDeclarationSyntax declared, RuleContext context)
    {
        var kind = declared is RecordDeclarationSyntax ? "record struct " : "struct ";
        var changing = MemberContracts.Changing(type).Select(static member => member.Name).ToArray();
        var measured = kind + type.Name + (changing.Length is 0 ? " is not readonly" : " can change after construction: " + string.Join(", ", changing));
        var positional = declared.ParameterList?.Parameters.Select(static parameter => parameter.Identifier.ValueText) ?? [];
        var named = changing.Except(positional, StringComparer.Ordinal).ToArray();

        return new(measured, "readonly " + kind + type.Name + (named.Length is 0 ? "" : Members(named, context) + "; a change returns a new " + type.Name));
    }

    private static string Members(string[] names, RuleContext context) =>
        ", with " + string.Join(", ", names) + (context.Compiles(LanguageFeature.InitAccessor) ? " readonly or init" : " readonly or get-only");
}
