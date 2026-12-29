using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DataClasses
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ImmutableData, [SyntaxKind.ClassDeclaration], Judge),
    ];

    public static bool IsReported(ClassDeclarationSyntax declared, RuleContext context) =>
        HoldsOnlyProperties(declared) && MayBeRecord(declared, context) && context.CompilesOrSkips(PolicyRule.ImmutableData, LanguageFeature.Record);

    private static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not ClassDeclarationSyntax declared || !HoldsOnlyProperties(declared))
            return [];

        if (context.Model is null)
            return LifetimeScope.Candidate;

        return IsReported(declared, context) ? [Hit(declared)] : [];
    }

    private static bool HoldsOnlyProperties(ClassDeclarationSyntax declared) =>
        !IsMoreThanData(declared)
        && declared.Members.All(IsPlain)
        && declared.Members.OfType<PropertyDeclarationSyntax>().Any(static property => property.AccessorList is not null);

    private static bool IsMoreThanData(ClassDeclarationSyntax declared) =>
        declared.ParameterList is not null
        || declared.Modifiers.Any(static modifier => modifier.Kind() is SyntaxKind.StaticKeyword or SyntaxKind.AbstractKeyword or SyntaxKind.PartialKeyword);

    private static bool IsPlain(MemberDeclarationSyntax member) =>
        member is PropertyDeclarationSyntax property
        && !property.Modifiers.Any(SyntaxKind.StaticKeyword)
        && property.AccessorList?.Accessors.Any(IsWrittenSetter) is not true;

    private static bool IsWrittenSetter(AccessorDeclarationSyntax accessor) =>
        !accessor.IsKind(SyntaxKind.GetAccessorDeclaration) && (accessor.Body ?? (SyntaxNode?)accessor.ExpressionBody) is not null;

    private static bool MayBeRecord(ClassDeclarationSyntax declared, RuleContext context) =>
        context.DeclaredBy(declared) is INamedTypeSymbol { BaseType.SpecialType: SpecialType.System_Object } type
        && !MutableByDesign.Covers(type, context)
        && !type.GetMembers().OfType<IPropertySymbol>().Any(property => MustBeSet(property, context));

    private static bool MustBeSet(IPropertySymbol property, RuleContext context) =>
        MemberContracts.NeedsSetter(property) || (property.SetMethod is { IsInitOnly: false } && ProjectWrites.SetsLater(property, context));

    private static RuleHit Hit(ClassDeclarationSyntax declared)
    {
        var changes = declared.Members.OfType<PropertyDeclarationSyntax>().Any(SettableProperties.HasSetter);
        var record = string.Concat(declared.Modifiers.Count > 0 ? declared.Modifiers + " " : "", "record ", declared.Identifier.ValueText, declared.TypeParameterList?.ToString());
        var derived = declared.Modifiers.Any(SyntaxKind.SealedKeyword) ? "" : ", and a derived class becomes a record too";

        return new(
            "class " + declared.Identifier.ValueText + " only holds data" + (changes ? " that can change" : ""),
            record + (changes ? ", with init instead of set, and a copy made using with where it changes" : "") + "; equal values then compare equal" + derived)
        {
            Advisory = !changes,
        };
    }
}
