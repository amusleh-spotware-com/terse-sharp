using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class AssertMocks
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.TestStrength, [SyntaxKind.InvocationExpression], Unmarked)];

    private static ImmutableArray<RuleHit> Unmarked(SyntaxNode node, RuleContext context)
    {
        if (Verified(node) is not { } mock || MarksAny(node))
            return [];

        if (context.Model is null)
            return ExceptionSyntax.Candidate;

        var name = mock.Identifier.ValueText;

        return RuleGuards.IsNamed(context.TypeOf(mock), "Moq.Mock`1") && context.SymbolOf(mock) is { } symbol && StaysHere(symbol, node, context)
            ? [new(name + ".Verify() checks only setups marked Verifiable, and " + name + " has none", name + ".VerifyAll(), or pass the expected call to Verify") { Advisory = true }]
            : [];
    }

    private static IdentifierNameSyntax? Verified(SyntaxNode node) => node is InvocationExpressionSyntax
    {
        ArgumentList.Arguments.Count: 0,
        Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Verify", Expression: IdentifierNameSyntax mock },
    } ? mock : null;

    private static bool MarksAny(SyntaxNode node) => node.AncestorsAndSelf().Last()
        .DescendantNodes()
        .Any(static name => name is SimpleNameSyntax { Identifier.ValueText: "Verifiable" });

    private static bool StaysHere(ISymbol mock, SyntaxNode node, RuleContext context) =>
        IsMadeHere(mock, context)
        && node.Ancestors().OfType<TypeDeclarationSyntax>().LastOrDefault() is { } owner
        && owner.DescendantNodes().OfType<IdentifierNameSyntax>().Where(use => IsUseOf(use, mock, context)).All(IsPlainUse);

    private static bool IsMadeHere(ISymbol mock, RuleContext context) =>
        mock is ILocalSymbol or IFieldSymbol { DeclaredAccessibility: Accessibility.Private, ContainingType.DeclaringSyntaxReferences.Length: 1 }
        && mock.DeclaringSyntaxReferences is [var only]
        && only.GetSyntax(context.Token) is VariableDeclaratorSyntax { Initializer: null or { Value: BaseObjectCreationExpressionSyntax } };

    private static bool IsUseOf(IdentifierNameSyntax use, ISymbol mock, RuleContext context) =>
        use.Identifier.ValueText.Equals(mock.Name, StringComparison.Ordinal) && SymbolEqualityComparer.Default.Equals(context.SymbolOf(use), mock);

    private static bool IsPlainUse(IdentifierNameSyntax use) => use.Parent switch
    {
        AssignmentExpressionSyntax assignment => assignment.Left == use && assignment.Right is BaseObjectCreationExpressionSyntax,
        _ => LibraryNames.IsReceiver(use),
    };
}
