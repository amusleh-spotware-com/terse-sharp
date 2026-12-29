using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class DeadBanIds
{
    private const string MemoKey = "policy-ban";

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        var index = BanIndex.For(context);

        if (node is not CompilationUnitSyntax || index.Verified || index.Listed.IsEmpty)
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        Verify(index, context);

        return [];
    }

    private static void Verify(BanIndex index, RuleContext context)
    {
        if (context.Compilations.IsDefaultOrEmpty)
            return;

        index.Verified = true;

        foreach (var entry in index.Listed)
        {
            if (Reason(entry.Id, context) is { } reason && OfferMemo.First(MemoKey, context.Project?.Solution.FilePath + "|" + entry.Id))
                context.Notes.TryAdd(entry.Origin + ": " + entry.Id + " " + reason, 0);
        }
    }

    private static string? Reason(string id, RuleContext context)
    {
        if (id.Contains(".op_", StringComparison.Ordinal))
            return "is an operator, which is not judged";

        return context.Compilations.Any(compilation => BanIds.Resolves(id, compilation))
            ? null
            : "resolves to nothing in " + (context.Project?.Name ?? context.Compilations[0].AssemblyName) + ", the one project checked";
    }
}
