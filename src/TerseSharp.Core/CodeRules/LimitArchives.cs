using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class LimitArchives
{
    private static readonly FrozenSet<string> Unpackers =
        FrozenSet.Create(StringComparer.Ordinal, "ZipArchive", "GZipStream", "BrotliStream", "DeflateStream", "ZLibStream");

    private static readonly FrozenSet<string> Whole = FrozenSet.Create(
        StringComparer.Ordinal,
        "CopyTo", "CopyToAsync", "ReadToEnd", "ReadToEndAsync", "Deserialize", "DeserializeAsync",
        "ExtractToFile", "ExtractToFileAsync", "ExtractToDirectory", "ExtractToDirectoryAsync");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.ResourceLimits, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression, SyntaxKind.InvocationExpression], Unpacked),
    ];

    private static ImmutableArray<RuleHit> Unpacked(SyntaxNode node, RuleContext context)
    {
        if (!Unpacks(node) || CallArguments.ListOf(node) is not [var packed, ..])
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return LimitSources.IsUpload(packed.Expression, context) && IsReadWhole(WebGuards.ScopeOf(node), context)
            ? [new("unpacks " + RuleGuards.Shown(packed.Expression) + " with no limit, so a small upload can grow until the memory or the disk is full", "count the bytes while you copy and stop above the size you accept") { Advisory = true }]
            : [];
    }

    private static bool Unpacks(SyntaxNode node) => node is InvocationExpressionSyntax call
        ? CallSyntax.NameOf(call.Expression).StartsWith("ExtractToDirectory", StringComparison.Ordinal) && CallSyntax.ReceiverOf(call.Expression) is { } owner && CallSyntax.NameOf(owner) is "ZipFile"
        : Unpackers.Contains(CreatedTypes.NameOf(node));

    private static bool IsReadWhole(SyntaxNode scope, RuleContext context) =>
        scope.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call => ReadsWhole(call, context)) && !scope.DescendantNodes().Any(node => LimitSources.Limits(node, context));

    private static bool ReadsWhole(InvocationExpressionSyntax call, RuleContext context) => Whole.Contains(CallSyntax.NameOf(call.Expression))
        && CallSyntax.ReceiverOf(call.Expression) is { } source
        && !WebInputs.IsFormFile(context.TypeOf(source));
}

internal static class LimitSources
{
    private static readonly string[] Words = ["Length", "Max", "Limit", "Size"];

    private const int Deepest = 4;

    public static bool IsUpload(ExpressionSyntax stream, RuleContext context) => IsUpload(stream, context, 0);

    private static bool IsUpload(ExpressionSyntax stream, RuleContext context, int hops) => hops <= Deepest && OperandSyntax.Stripped(stream) switch
    {
        InvocationExpressionSyntax call => CallSyntax.NameOf(call.Expression) is "OpenReadStream" && WebInputs.IsFormFile(context.SymbolOf(call)?.ContainingType),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Body" } body => RuleGuards.IsOrDerivesFrom(context.TypeOf(body.Expression), AspNetTypes.HttpRequest),
        IdentifierNameSyntax local when LocalOrigins.ValueOf(local, context) is { } origin => IsUpload(origin, context, hops + 1),
        _ => false,
    };

    public static bool Limits(SyntaxNode node, RuleContext context) => node switch
    {
        BinaryExpressionSyntax test when IsRange(test) => Words.Any(word => test.ToString().Contains(word, StringComparison.OrdinalIgnoreCase)) && !IsUploadSize(test.Left, context) && !IsUploadSize(test.Right, context),
        InvocationExpressionSyntax call => IsBounded(CallSyntax.NameOf(call.Expression)),
        BaseObjectCreationExpressionSyntax => IsBounded(CreatedTypes.NameOf(node)),
        _ => false,
    };

    private static bool IsRange(BinaryExpressionSyntax test) =>
        test.Kind() is SyntaxKind.GreaterThanExpression or SyntaxKind.GreaterThanOrEqualExpression or SyntaxKind.LessThanExpression or SyntaxKind.LessThanOrEqualExpression;

    private static bool IsUploadSize(ExpressionSyntax side, RuleContext context) =>
        side is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Length", Expression: var file } && WebInputs.IsFormFile(context.TypeOf(file));

    private static bool IsBounded(string name) =>
        name.Contains("Limit", StringComparison.Ordinal) || name.Contains("Bounded", StringComparison.Ordinal);
}
