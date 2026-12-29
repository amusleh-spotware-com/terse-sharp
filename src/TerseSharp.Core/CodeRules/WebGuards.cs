using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct WebTrail(FrozenSet<string> Names, string Model)
{
    public bool Carries(ExpressionSyntax? value) => value is not null && Names.Contains(Bare(value).ToString());

    public bool IsModel(ExpressionSyntax value) => Model.Length > 0 && string.Equals(Bare(value).ToString(), Model, StringComparison.Ordinal);

    private static ExpressionSyntax Bare(ExpressionSyntax value) => value switch
    {
        ParenthesizedExpressionSyntax inner => Bare(inner.Expression),
        PostfixUnaryExpressionSyntax asserted => Bare(asserted.Operand),
        ObjectCreationExpressionSyntax { ArgumentList.Arguments: [var given, ..] } => Bare(given.Expression),
        _ => value,
    };
}

internal static class WebGuards
{
    private static readonly FrozenSet<string> Plain = FrozenSet.Create(
        StringComparer.Ordinal,
        "nameof", "IsNullOrEmpty", "IsNullOrWhiteSpace", "ThrowIfNull", "ThrowIfNullOrEmpty", "ThrowIfNullOrWhiteSpace", "EndsWith", "WriteLine",
        "Trim", "TrimStart", "TrimEnd", "ToLower", "ToUpper", "ToLowerInvariant", "ToUpperInvariant", "ToString", "Concat", "Format", "EscapeDataString",
        "Combine", "Join", "GetFullPath", "GetExtension", "GetDirectoryName", "PhysicalFile", "File", "Ok", "NotFound", "BadRequest", "Content", "Json", "Problem",
        "Redirect", "RedirectPermanent", "RedirectPreserveMethod", "RedirectPermanentPreserveMethod", "LocalRedirect", "NavigateTo",
        "GetAsync", "GetStringAsync", "GetStreamAsync", "GetByteArrayAsync", "GetFromJsonAsync", "PostAsync", "PostAsJsonAsync", "PutAsync", "PutAsJsonAsync", "PatchAsync", "DeleteAsync");

    private static readonly FrozenSet<string> AddressParts =
        FrozenSet.Create(StringComparer.Ordinal, "Host", "Authority", "Scheme", "DnsSafeHost", "IdnHost", "IsAbsoluteUri", "IsLoopback");

    public static SyntaxNode ScopeOf(SyntaxNode node) => node.Ancestors().LastOrDefault(IsFunction) ?? node.SyntaxTree.GetRoot();

    public static bool IsJudged(ExpressionSyntax input, RuleContext context)
    {
        var scope = input is IdentifierNameSyntax && context.SymbolOf(input) is IPropertySymbol && input.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } owner ? owner : ScopeOf(input);
        var trail = new WebTrail(
            CarriersOf(scope, input, context).Append(input.ToString()).ToFrozenSet(StringComparer.Ordinal),
            input is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax model } ? model.Identifier.ValueText : "");

        return scope.DescendantNodes().Any(node => WebJudges.Judges(node, trail));
    }

    public static bool IsPlain(InvocationExpressionSyntax call, string name) =>
        Plain.Contains(name) || name.StartsWith("Log", StringComparison.Ordinal) || IsFileCall(call);

    public static bool IsAddressPart(string name) => AddressParts.Contains(name);

    private static bool IsFileCall(InvocationExpressionSyntax call) =>
        CallSyntax.ReceiverOf(call.Expression) is { } owner && CallSyntax.NameOf(owner) is "File" or "Directory";

    private static bool IsFunction(SyntaxNode node) =>
        AsyncScope.IsFunction(node) && node is not (BaseTypeDeclarationSyntax or BaseNamespaceDeclarationSyntax or GlobalStatementSyntax);

    private static IEnumerable<string> CarriersOf(SyntaxNode scope, ExpressionSyntax input, RuleContext context) => scope
        .DescendantNodes()
        .OfType<VariableDeclaratorSyntax>()
        .Where(declared => context.DeclaredBy(declared) is ILocalSymbol local && WebInputs.IsText(local.Type) && IsMadeFrom(declared, input, context))
        .Select(static declared => declared.Identifier.ValueText);

    private static bool IsMadeFrom(VariableDeclaratorSyntax declared, ExpressionSyntax input, RuleContext context) =>
        declared.Initializer is { Value: var given } && WebTexts.Values(given, context).Any(value => OperandSyntax.AreSame(value, input));
}

internal static class WebJudges
{
    public static bool Judges(SyntaxNode node, WebTrail trail) => node switch
    {
        InvocationExpressionSyntax call => IsJudge(call, trail),
        MemberAccessExpressionSyntax part => WebGuards.IsAddressPart(part.Name.Identifier.ValueText) && trail.Carries(part.Expression),
        IsPatternExpressionSyntax test => trail.Carries(test.Expression) && test.Pattern.DescendantNodesAndSelf().Any(IsWord),
        BinaryExpressionSyntax { RawKind: (int)SyntaxKind.EqualsExpression or (int)SyntaxKind.NotEqualsExpression } test => Compares(test.Left, test.Right, trail) || Compares(test.Right, test.Left, trail),
        SwitchExpressionSyntax choice => trail.Carries(choice.GoverningExpression),
        SwitchStatementSyntax choice => trail.Carries(choice.Expression),
        _ => false,
    };

    private static bool IsJudge(InvocationExpressionSyntax call, WebTrail trail)
    {
        var name = CallSyntax.NameOf(call.Expression);
        var given = call.ArgumentList.Arguments;

        if (TextChecks.IsCheckName(name) && given.Any(argument => trail.IsModel(argument.Expression)))
            return true;

        return !WebGuards.IsPlain(call, name) && (trail.Carries(CallSyntax.ReceiverOf(call.Expression)) || given.Any(argument => trail.Carries(argument.Expression)));
    }

    private static bool Compares(ExpressionSyntax value, ExpressionSyntax other, WebTrail trail) => trail.Carries(value) && !IsNothing(other);

    private static bool IsNothing(ExpressionSyntax value) =>
        value is LiteralExpressionSyntax { Token.Value: "" } || value.IsKind(SyntaxKind.NullLiteralExpression) || CallSyntax.NameOf(value) is "Empty";

    private static bool IsWord(SyntaxNode node) => node is LiteralExpressionSyntax { Token.Value: string { Length: > 0 } };
}
