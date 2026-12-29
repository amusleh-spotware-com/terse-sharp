using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UndisposedMemory
{
    private const string DeleteObject = "DeleteObject";

    private static readonly FrozenDictionary<string, string> Frees = new Dictionary<string, string>
    {
        ["AllocHGlobal"] = "FreeHGlobal",
        ["AllocCoTaskMem"] = "FreeCoTaskMem",
        ["Alloc"] = "Free",
        ["AllocZeroed"] = "Free",
        ["AlignedAlloc"] = "AlignedFree",
        ["GetHbitmap"] = DeleteObject,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.Undisposed, [SyntaxKind.InvocationExpression], Allocated)];

    private static ImmutableArray<RuleHit> Allocated(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access } call || !Frees.TryGetValue(access.Name.Identifier.ValueText, out var free) || Holder(call) is not { } holder)
            return [];

        if (context.Model is not null && !IsLeaked(access, holder, free, context))
            return [];

        return [new("allocates with " + RuleGuards.Shown(access) + " and never calls " + free, "free it in a finally: " + Release(access.Expression.ToString(), free, NameOf(holder)))];
    }

    private static bool IsLeaked(MemberAccessExpressionSyntax access, SyntaxNode holder, string free, RuleContext context) =>
        IsAllocator(access, context) && IsOwnVariable(holder, context) && IsNeverFreed(holder, free, context);

    private static bool IsAllocator(MemberAccessExpressionSyntax access, RuleContext context) =>
        context.SymbolOf(access)?.ContainingType is { } type
        && RuleGuards.FullName(type) is "System.Runtime.InteropServices.Marshal" or "System.Runtime.InteropServices.NativeMemory" or "System.Runtime.InteropServices.GCHandle" or "System.Drawing.Bitmap";

    private static SyntaxNode? Holder(ExpressionSyntax value) => LifetimeScope.Whole(value).Parent switch
    {
        CastExpressionSyntax cast => Holder(cast),
        EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declared } => declared,
        AssignmentExpressionSyntax { Left: IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax } } assigned => assigned.Left,
        _ => null,
    };

    private static string NameOf(SyntaxNode holder) => holder switch
    {
        VariableDeclaratorSyntax declared => declared.Identifier.ValueText,
        MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
        _ => holder.ToString(),
    };

    private static bool IsOwnVariable(SyntaxNode holder, RuleContext context) =>
        (holder is VariableDeclaratorSyntax ? context.DeclaredBy(holder) : context.SymbolOf(holder)) is ILocalSymbol or IFieldSymbol { DeclaredAccessibility: Accessibility.Private };

    private static bool IsNeverFreed(SyntaxNode holder, string free, RuleContext context)
    {
        if (LifetimeScope.Owner(holder) is not { } owner)
            return false;

        var parts = LifetimeScope.Parts(owner, context);

        return !LifetimeScope.Named(parts, free).Any() && LifetimeScope.Named(parts, NameOf(holder)).All(StaysHere);
    }

    private static bool StaysHere(IdentifierNameSyntax use) => LifetimeUses.IsMemberName(use) || IsRead(LifetimeScope.Whole(use));

    private static bool IsRead(ExpressionSyntax whole) => whole.Parent switch
    {
        MemberAccessExpressionSyntax or ElementAccessExpressionSyntax or BinaryExpressionSyntax => true,
        PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PointerIndirectionExpression } => true,
        AssignmentExpressionSyntax assigned => assigned.Left == whole,
        ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Marshal" or "NativeMemory" or "Imaging" } } } } => true,
        _ => false,
    };

    private static string Release(string container, string free, string name) => (container, free) switch
    {
        (_, DeleteObject) => "DeleteObject(" + name + ")",
        ("GCHandle", _) => name + ".Free()",
        _ => container + "." + free + "(" + name + ")",
    };
}
