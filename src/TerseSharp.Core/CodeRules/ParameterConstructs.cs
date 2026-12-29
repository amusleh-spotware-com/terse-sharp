using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ParameterConstructs
{
    private static readonly FrozenSet<string> CallerFilled =
        new[] { "CallerMemberName", "CallerFilePath", "CallerLineNumber", "CallerArgumentExpression" }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> CalledByFramework = new[]
    {
        "Theory", "InlineData", "TestCase", "DataTestMethod", "DataRow", "Arguments", "HttpGet", "HttpPost", "HttpPut", "HttpPatch", "HttpDelete",
        "HttpHead", "McpServerTool",
    }.ToFrozenSet(StringComparer.Ordinal);

    public static ImmutableArray<ConstructShape> Shapes { get; } =
    [
        new("outParameter", [SyntaxKind.MethodDeclaration], Out),
        new("optionalParameter", [SyntaxKind.MethodDeclaration, SyntaxKind.ConstructorDeclaration], Optional),
        new("boolParameter", [SyntaxKind.MethodDeclaration], Bool),
    ];

    private static ImmutableArray<RuleHit> Out(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax method || IsOutIdiom(method.Identifier.ValueText))
            return [];

        return Hits(method, context, static parameter => parameter.Modifiers.Any(SyntaxKind.OutKeyword), parameter =>
            new(method.Identifier.ValueText + " hands back " + parameter.Identifier.ValueText + " through an out parameter", "return the value, or a record that holds every result"));
    }

    private static ImmutableArray<RuleHit> Optional(SyntaxNode node, RuleContext context) => node is BaseMethodDeclarationSyntax member && !ForcedMember.Carries(member, CalledByFramework)
        ? Hits(member, context, IsOptional, static parameter =>
            new("gives " + parameter.Identifier.ValueText + " a default value", "make " + parameter.Identifier.ValueText + " required, or add an overload without it"))
        : [];

    private static ImmutableArray<RuleHit> Bool(SyntaxNode node, RuleContext context)
    {
        if (node is not MethodDeclarationSyntax method || !ForcedMember.IsPublic(method) || IsBoolIdiom(method))
            return [];

        return Hits(method, context, IsFlag, parameter =>
            new(method.Identifier.ValueText + " takes the bool " + parameter.Identifier.ValueText, "take an enum that names both cases, or write two methods"));
    }

    private static ImmutableArray<RuleHit> Hits(BaseMethodDeclarationSyntax member, RuleContext context, Func<ParameterSyntax, bool> isBanned, Func<ParameterSyntax, RuleHit> hit)
    {
        var banned = member.ParameterList.Parameters.Where(isBanned).ToArray();

        return banned.Length is 0 || ForcedMember.IsDictated(member, context)
            ? []
            : [.. banned.Select(parameter => hit(parameter) with { At = parameter })];
    }

    private static bool IsOutIdiom(string name) =>
        name is "Deconstruct" or "Try" || (name.StartsWith("Try", StringComparison.Ordinal) && char.IsUpper(name[3]));

    private static bool IsBoolIdiom(MethodDeclarationSyntax method) =>
        method.Identifier.ValueText is "Dispose" || ForcedMember.Carries(method, CalledByFramework) || IsAttachedSetter(method);

    private static bool IsAttachedSetter(MethodDeclarationSyntax method) =>
        method.Modifiers.Any(SyntaxKind.StaticKeyword)
        && method.Identifier.ValueText.StartsWith("Set", StringComparison.Ordinal)
        && method.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(static call => CallSyntax.NameOf(call.Expression) is "SetValue");

    private static bool IsOptional(ParameterSyntax parameter) =>
        parameter is { Default: not null, Type: { } type }
        && type.GetLastToken().ValueText is not "CancellationToken"
        && !ForcedMember.Carries(parameter.AttributeLists, CallerFilled);

    private static bool IsFlag(ParameterSyntax parameter) =>
        parameter is { Type: PredefinedTypeSyntax { Keyword.ValueText: "bool" } }
        && !parameter.Modifiers.Any(static modifier => modifier.Kind() is SyntaxKind.OutKeyword or SyntaxKind.RefKeyword or SyntaxKind.ThisKeyword);
}
