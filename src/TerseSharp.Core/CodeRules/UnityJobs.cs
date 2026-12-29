using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UnityJobs
{
    private const string Marker = "IJob";

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.Unity, [SyntaxKind.StructDeclaration], Managed),
    ];

    private static ImmutableArray<RuleHit> Managed(SyntaxNode node, RuleContext context)
    {
        if (node is not StructDeclarationSyntax { BaseList: { } contracts } job || !contracts.ToString().Contains(Marker, StringComparison.Ordinal))
            return [];

        if (context.Model is null)
            return TypeFacts.Candidate;

        return context.DeclaredBy(job) is INamedTypeSymbol type && type.AllInterfaces.Any(IsJob)
            ? [.. job.Members.OfType<FieldDeclarationSyntax>().SelectMany(static field => field.Declaration.Variables).SelectMany(variable => Judged(variable, context))]
            : [];
    }

    private static bool IsJob(INamedTypeSymbol contract) =>
        contract.Name.StartsWith(Marker, StringComparison.Ordinal) && contract.ContainingNamespace.ToDisplayString() is "Unity.Jobs" or "UnityEngine.Jobs";

    private static ImmutableArray<RuleHit> Judged(VariableDeclaratorSyntax variable, RuleContext context) =>
        context.DeclaredBy(variable) is IFieldSymbol { IsStatic: false, Type.IsReferenceType: true } field
            ? [new(field.ContainingType.Name + "." + field.Name + " is a managed " + Shown(field.Type) + ", and a job struct holds no references", FixFor(field.Type)) { At = variable }]
            : [];

    private static string FixFor(ITypeSymbol type) => type is IArrayTypeSymbol { ElementType: { IsUnmanagedType: true } item }
        ? "declare it as NativeArray<" + Shown(item) + ">"
        : "copy what the job reads into value fields or a NativeArray";

    private static string Shown(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
}
