using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class QueryTextShapes
{
    private const string Ldap = "an LDAP filter";

    private const string XPath = "an XPath expression";

    private const string Bson = "BSON text";

    private static readonly FrozenDictionary<string, string> Readers = new Dictionary<string, string>
    {
        ["System.DirectoryServices.DirectorySearcher"] = Ldap,
        ["System.DirectoryServices.Protocols.SearchRequest"] = Ldap,
        ["System.Xml.XmlNode"] = XPath,
        ["System.Xml.XPath.XPathNavigator"] = XPath,
        ["System.Xml.XPath.XPathExpression"] = XPath,
        ["System.Xml.XPath.Extensions"] = XPath,
        ["MongoDB.Bson.BsonDocument"] = Bson,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenSet<string> Calls = FrozenSet.Create(
        StringComparer.Ordinal,
        "SelectNodes", "SelectSingleNode", "Select", "Evaluate", "Matches", "Compile", "Parse",
        "XPathSelectElement", "XPathSelectElements", "XPathEvaluate", "DirectorySearcher", "SearchRequest");

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.SecurityBasics, [SyntaxKind.SimpleAssignmentExpression], Assigned),
        new(PolicyRule.SecurityBasics, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression, SyntaxKind.InvocationExpression], Called),
    ];

    private static ImmutableArray<RuleHit> Assigned(SyntaxNode node, RuleContext context)
    {
        if (node is not AssignmentExpressionSyntax { Right: not LiteralExpressionSyntax } assignment || CallSyntax.NameOf(assignment.Left) is not "Filter")
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(assignment.Left) is IPropertySymbol { ContainingType: { } owner } ? Judged(owner, assignment.Right, context) : [];
    }

    private static ImmutableArray<RuleHit> Called(SyntaxNode node, RuleContext context)
    {
        if (!Calls.Contains(CalledName(node)) || !CallArguments.ListOf(node).Any(static argument => CouldBeJoined(argument.Expression)))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(node) is IMethodSymbol target
            ? Judged(target.ContainingType, CallArguments.Find(node, target, "filter", "ldapFilter", "xpath", "expression", "json"), context)
            : [];
    }

    private static ImmutableArray<RuleHit> Judged(INamedTypeSymbol owner, ExpressionSyntax? text, RuleContext context)
    {
        if (text is null || !Readers.TryGetValue(RuleGuards.FullName(owner), out var language))
            return [];

        return BuiltText.Outside(text, context).FirstOrDefault(static part => !part.IsFragment) is { } joined
            ? [new("joins " + joined.Shown + " into " + language, FixFor(language, joined.Shown))]
            : [];
    }

    private static string FixFor(string language, string value) => language switch
    {
        Ldap => "escape " + value + @" first: \ * ( ) and NUL become \5c \2a \28 \29 \00",
        XPath => "keep the path constant and compare " + value + " with the value of each node in C#",
        _ => "build the document from values with new BsonDocument(name, value), so " + value + " stays a value",
    };

    private static string CalledName(SyntaxNode node) =>
        node is InvocationExpressionSyntax call ? CallSyntax.NameOf(call.Expression) : CreatedTypes.NameOf(node);

    private static bool CouldBeJoined(ExpressionSyntax text) =>
        text is InterpolatedStringExpressionSyntax or IdentifierNameSyntax or InvocationExpressionSyntax or ConditionalExpressionSyntax || text.IsKind(SyntaxKind.AddExpression);
}
