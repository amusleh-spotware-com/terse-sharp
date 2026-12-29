using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TokenAcceptance
{
    public static ImmutableArray<RuleHit> Methods(SyntaxNode node, RuleContext context)
    {
        if (context.IsTest || node is not MethodDeclarationSyntax method || !CanChange(method))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        if (context.DeclaredBy(method) is not IMethodSymbol declared || IsContract(declared) || FirstDeafCall(method, context) is not { } call)
            return [];

        return
        [
            new(
                string.Create(CultureInfo.InvariantCulture, $"{declared.Name} calls {CallSyntax.TextOf(call.Expression)}, which takes a token, and has none to pass"),
                PackedApi.Shows(declared, context)
                    ? "add an overload of " + declared.Name + " that takes a CancellationToken cancellationToken"
                    : string.Create(CultureInfo.InvariantCulture, $"add CancellationToken cancellationToken{(IsPublic(declared) ? " = default" : "")} as the last parameter of {declared.Name}")),
        ];
    }

    private static bool CanChange(MethodDeclarationSyntax method) =>
        method.Modifiers.Any(SyntaxKind.AsyncKeyword) && !method.Modifiers.Any(SyntaxKind.OverrideKeyword) && !IsFixed(method);

    private static bool IsFixed(MethodDeclarationSyntax method) =>
        method.ExplicitInterfaceSpecifier is not null || method.ReturnType is PredefinedTypeSyntax || IsCalledByOthers(method);

    private static bool IsCalledByOthers(MethodDeclarationSyntax method) =>
        method.Identifier.ValueText is "Main" || IsRunByAttribute(method) || HasFixedParameters(method.ParameterList.Parameters);

    private static bool HasFixedParameters(SeparatedSyntaxList<ParameterSyntax> parameters) =>
        parameters.Any(static parameter => parameter.Modifiers.Any(SyntaxKind.ParamsKeyword))
            || (parameters is [_, { Type: { } second }] && second.ToString().Contains(nameof(EventArgs), StringComparison.Ordinal));

    private static bool IsContract(IMethodSymbol method) => method.ContainingType.AllInterfaces
        .SelectMany(contract => contract.GetMembers(method.Name))
        .Any(member => MethodTwins.IsSame(method.ContainingType.FindImplementationForInterfaceMember(member), method));

    private static InvocationExpressionSyntax? FirstDeafCall(MethodDeclarationSyntax method, RuleContext context) => method.DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .FirstOrDefault(call => !TokenScope.IsCleanup(call) && TokenSlot.Open(call, context) is not null && !TokenReach.HasAny(call, context));

    private static bool IsPublic(IMethodSymbol method) =>
        method.DeclaredAccessibility is Accessibility.Public && Outer(method.ContainingType).All(static type => type.DeclaredAccessibility is Accessibility.Public);

    private static IEnumerable<INamedTypeSymbol> Outer(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
            yield return current;
    }

    private static bool IsRunByAttribute(MethodDeclarationSyntax method) => PolicyService.IsTest(method) || method.AttributeLists
        .SelectMany(static list => list.Attributes)
        .Any(static attribute => attribute.Name.ToString() is "Benchmark" or "GlobalSetup" or "GlobalCleanup" or "IterationSetup" or "IterationCleanup");
}
