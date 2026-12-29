using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core.CodeRules;

internal sealed record RuleHit(string Measured, string Fix)
{
    public SyntaxNode? At { get; init; }

    public TextSpan? Span { get; init; }

    public PolicyAction? Action { get; init; }

    public string? Shape { get; init; }

    public bool Advisory { get; init; }
}

internal sealed record CodeRule(PolicyRule Rule, ImmutableArray<SyntaxKind> Kinds, Func<SyntaxNode, RuleContext, ImmutableArray<RuleHit>> Judge)
{
    public bool Syntactic { get; init; }

    public string Shape { get; init; } = Judge.Method.DeclaringType?.FullName + "." + Judge.Method.Name;
}

internal readonly record struct RuleMatch(CodeRule Rule, SyntaxNode Node, RuleHit Hit);
