using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ArchivePathShapes
{
    private static readonly FrozenSet<string> Writes = FrozenSet.Create(
        StringComparer.Ordinal,
        "ExtractToFile", "ExtractToFileAsync", "Create", "CreateText", "OpenWrite", "CreateDirectory",
        "WriteAllBytes", "WriteAllBytesAsync", "WriteAllText", "WriteAllTextAsync");

    private static readonly string[] Guards = ["StartsWith", "GetRelativePath", "Safe", "Inside", "Within", "Under"];

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.InvocationExpression], Combined),
    ];

    private static ImmutableArray<RuleHit> Combined(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Combine" or "Join" } access, ArgumentList.Arguments: [var root, _, ..] parts } || CallSyntax.NameOf(access.Expression) is not "Path")
            return [];

        var entry = parts.Select(static part => EntryName(part.Expression)).FirstOrDefault(name => name is not null && (context.Model is null || IsEntryPath(context.SymbolOf(name))));
        var folder = RuleGuards.Shown(root);

        return entry is not null && IsWrittenUnchecked(node)
            ? [new("writes to a path made from " + RuleGuards.Shown(entry) + " without a check that it stays inside " + folder, "take Path.GetFullPath of the result and refuse it unless it starts with the full path of " + folder + " and a separator")]
            : [];
    }

    private static MemberAccessExpressionSyntax? EntryName(ExpressionSyntax part) => OperandSyntax.Stripped(part) switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "FullName" or "Name" } name => name,
        IdentifierNameSyntax local when LocalOrigins.DeclaredOnce(local)?.Initializer?.Value is MemberAccessExpressionSyntax origin => EntryName(origin),
        _ => null,
    };

    private static bool IsEntryPath(ISymbol? name) => name switch
    {
        IPropertySymbol { Name: "FullName", ContainingType: var owner } => RuleGuards.IsNamed(owner, "System.IO.Compression.ZipArchiveEntry"),
        IPropertySymbol { Name: "Name", ContainingType: var owner } => RuleGuards.IsNamed(owner, "System.Formats.Tar.TarEntry"),
        _ => false,
    };

    private static bool IsWrittenUnchecked(SyntaxNode node)
    {
        var member = ValueShapes.MemberOf(node);
        var calls = member.DescendantNodes().OfType<InvocationExpressionSyntax>().Select(static call => CallSyntax.NameOf(call.Expression)).ToArray();
        var writes = calls.Any(Writes.Contains) || member.DescendantNodes().Any(static made => CreatedTypes.NameOf(made) is "FileStream");

        return writes && !calls.Any(IsGuard);
    }

    private static bool IsGuard(string name) =>
        TextChecks.IsCheckName(name) || Guards.Any(guard => name.Contains(guard, StringComparison.Ordinal));
}
