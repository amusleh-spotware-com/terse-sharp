using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityTypes
{
    public const string Root = "UnityEngine.Object";
    public const string Behaviour = "UnityEngine.MonoBehaviour";
    public const string Component = "UnityEngine.Component";
    public const string GameObject = "UnityEngine.GameObject";

    private static readonly FrozenSet<string> AnyThread = FrozenSet.Create(StringComparer.Ordinal, "destroyCancellationToken", "GetInstanceID", "GetHashCode", "Equals", "ReferenceEquals");

    public static bool IsObject(ITypeSymbol? type) => type is ITypeParameterSymbol open
        ? open.ConstraintTypes.Any(IsObject)
        : RuleGuards.IsOrDerivesFrom(type, Root);

    public static bool IsBehaviour(ITypeSymbol? type) => RuleGuards.IsOrDerivesFrom(type, Behaviour);

    public static INamedTypeSymbol? Owner(SyntaxNode node, RuleContext context) =>
        node.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } type ? context.DeclaredBy(type) as INamedTypeSymbol : null;

    public static bool IsMemberOf(ISymbol? member, string type) => RuleGuards.IsNamed(member?.ContainingType, type);

    public static bool IsSceneMember(ISymbol? member) =>
        member is IPropertySymbol or IMethodSymbol { MethodKind: MethodKind.Ordinary }
        && !AnyThread.Contains(member.Name)
        && IsScene(member.ContainingType);

    public static ExpressionSyntax Whole(SimpleNameSyntax name)
    {
        ExpressionSyntax access = name.Parent is MemberAccessExpressionSyntax outer && outer.Name == name ? outer : name;

        return access.Parent is InvocationExpressionSyntax call && call.Expression == access ? call : access;
    }

    public static bool IsNameOnly(SyntaxNode name) =>
        name.Ancestors().OfType<InvocationExpressionSyntax>().Any(static call => CallSyntax.NameOf(call.Expression) is "nameof");

    private static bool IsScene(INamedTypeSymbol? type) =>
        type is { ContainingNamespace.Name: "UnityEngine" }
        && (RuleGuards.FullName(type) is Root or GameObject || RuleGuards.IsOrDerivesFrom(type, Component));
}
