using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnsafeConstructs
{
    private const string Fix = "use Span<T>, MemoryMarshal or a SafeHandle instead of the pointer";

    public static ImmutableArray<ConstructShape> Shapes { get; } =
    [
        ConstructShape.Plain("unsafe", [SyntaxKind.UnsafeStatement], static _ => [new("opens an unsafe block", Fix)]),
        ConstructShape.Plain(
            "unsafe",
            [
                SyntaxKind.ClassDeclaration, SyntaxKind.StructDeclaration, SyntaxKind.RecordDeclaration, SyntaxKind.RecordStructDeclaration,
                SyntaxKind.InterfaceDeclaration, SyntaxKind.MethodDeclaration, SyntaxKind.ConstructorDeclaration, SyntaxKind.PropertyDeclaration,
                SyntaxKind.FieldDeclaration, SyntaxKind.DelegateDeclaration, SyntaxKind.OperatorDeclaration, SyntaxKind.LocalFunctionStatement,
            ],
            Marked),
        ConstructShape.Plain("finalizer", [SyntaxKind.DestructorDeclaration], Finalizer),
    ];

    private static ImmutableArray<RuleHit> Marked(SyntaxNode node)
    {
        var modifiers = node switch
        {
            LocalFunctionStatementSyntax local => local.Modifiers,
            MemberDeclarationSyntax member when !IsInterop(member) => member.Modifiers,
            _ => default,
        };

        return modifiers.Any(SyntaxKind.UnsafeKeyword) ? [new("has the unsafe modifier", Fix)] : [];
    }

    private static bool IsInterop(MemberDeclarationSyntax member) =>
        ForcedMember.IsInterop(member) || (member is TypeDeclarationSyntax type && type.Members.Any(ForcedMember.IsInterop));

    private static ImmutableArray<RuleHit> Finalizer(SyntaxNode node) => node is DestructorDeclarationSyntax declared
        ? [new("declares the finalizer ~" + declared.Identifier.ValueText, "hold the handle in a SafeHandle and implement IDisposable")]
        : [];
}
