using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal sealed record RuleHit(string Measured, string Fix)
{
    public SyntaxNode? At { get; init; }

    public PolicyAction? Action { get; init; }

    public bool Advisory { get; init; }
}

internal sealed record CodeRule(PolicyRule Rule, ImmutableArray<SyntaxKind> Kinds, Func<SyntaxNode, RuleContext, ImmutableArray<RuleHit>> Judge)
{
    public bool Syntactic { get; init; }
}

internal readonly record struct RuleMatch(CodeRule Rule, SyntaxNode Node, RuleHit Hit);
