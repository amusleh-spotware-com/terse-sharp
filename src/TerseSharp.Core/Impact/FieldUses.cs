using System.Collections.Frozen;
using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal sealed class FieldUses(Compilation compilation, SyntaxTree[] edited, CancellationToken cancellationToken)
{
    public static readonly FrozenSet<string> Warnings = FrozenSet.Create(StringComparer.Ordinal, "CS0067", "CS0169", "CS0414", "CS0649", "CS9265");

    private readonly Dictionary<string, FieldAccess> uses = [with(StringComparer.Ordinal)];
    private readonly Dictionary<SyntaxTree, SemanticModel> models = [];

    public static bool AreKept(IReadOnlyList<ChangedMember> members, BaselinePair baseline, JudgedTrees changed, CancellationToken cancellationToken)
    {
        if (members.Any(static member => Declares(member.Before) || Declares(member.After)))
            return false;

        var before = new FieldUses(baseline.Before, changed.Before, cancellationToken);
        var after = new FieldUses(baseline.After, changed.After, cancellationToken);

        foreach (var member in members)
        {
            before.Read(member.Before);
            after.Read(member.After);
        }

        return before.uses.All(used => after.Keeps(used.Key, used.Value, baseline)) && after.uses.Keys.All(used => before.uses.ContainsKey(used) || after.IsUnmoved(used, baseline));
    }

    private static bool Declares(SyntaxNode? member) => member is not null && member.DescendantNodesAndSelf(static node => node is MemberDeclarationSyntax).Any(static node => node is BaseFieldDeclarationSyntax field && !SurfaceSyntax.IsConstant(field));

    private bool Keeps(string field, FieldAccess held, BaselinePair baseline) =>
        (uses.GetValueOrDefault(field) == held && IsCertain(held)) || (Resolved(field) is { } symbol && !baseline.Warns(symbol) && IsProven(field, symbol));

    private bool IsUnmoved(string field, BaselinePair baseline) =>
        Resolved(field) is { } symbol && !baseline.Warns(symbol) && (baseline.Tells(symbol) || IsProven(field, symbol));

    private ISymbol? Resolved(string field) => DocumentationCommentId.GetFirstSymbolForDeclarationId(field, compilation);

    private static bool IsCertain(FieldAccess held) =>
        held.HasFlag(FieldAccess.Read) == held.HasFlag(FieldAccess.MayRead) && held.HasFlag(FieldAccess.Written) == held.HasFlag(FieldAccess.MayWrite);

    private void Read(SyntaxNode? member)
    {
        foreach (var name in member?.DescendantNodes().OfType<IdentifierNameSyntax>() ?? [])
        {
            if (Tracked(name) is { } field && field.GetDocumentationCommentId() is { } key)
                uses[key] = uses.GetValueOrDefault(key) | FieldMention.Of(name, Typed(field));
        }
    }

    private bool IsProven(string key, ISymbol field)
    {
        var proven = uses.GetValueOrDefault(key) | Initialized(field);

        foreach (var name in edited.SelectMany(tree => Mentions(field, tree)))
        {
            if (IsSettled(field, proven))
                return true;

            if (SymbolEqualityComparer.Default.Equals(Tracked(name), field))
                proven |= FieldMention.Of(name, Typed(field));
        }

        return IsSettled(field, proven);
    }

    private IEnumerable<IdentifierNameSyntax> Mentions(ISymbol field, SyntaxTree tree) => tree
        .GetRoot(cancellationToken)
        .DescendantNodes()
        .OfType<IdentifierNameSyntax>()
        .Where(name => string.Equals(name.Identifier.ValueText, field.Name, StringComparison.Ordinal));

    private static bool IsSettled(ISymbol field, FieldAccess proven) =>
        proven.HasFlag(FieldAccess.Read) && (field is IEventSymbol || proven.HasFlag(FieldAccess.Written));

    private static FieldAccess Initialized(ISymbol field) =>
        field.DeclaringSyntaxReferences is [var reference, ..] && reference.GetSyntax() is VariableDeclaratorSyntax { Initializer: not null } ? FieldAccess.Written : FieldAccess.None;

    private static ITypeSymbol Typed(ISymbol field) => field is IEventSymbol declared ? declared.Type : ((IFieldSymbol)field).Type;

    private ISymbol? Tracked(IdentifierNameSyntax name) => Bound(name) switch
    {
        IFieldSymbol { IsConst: false } field when IsOurs(field) && !IsExposed(field) => field.OriginalDefinition,
        IEventSymbol declared when IsOurs(declared) => declared.OriginalDefinition,
        _ => null,
    };

    private ISymbol? Bound(IdentifierNameSyntax name)
    {
        ref var model = ref CollectionsMarshal.GetValueRefOrAddDefault(models, name.SyntaxTree, out _);
        model ??= compilation.GetSemanticModel(name.SyntaxTree);
        var info = model.GetSymbolInfo(name, cancellationToken);

        return info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
    }

    private bool IsOurs(ISymbol field) => SymbolEqualityComparer.Default.Equals(field.ContainingAssembly, compilation.Assembly);

    private static bool IsExposed(ISymbol field)
    {
        for (var symbol = field; symbol is not null and not INamespaceSymbol; symbol = symbol.ContainingSymbol)
        {
            if (symbol.DeclaredAccessibility is Accessibility.Private or Accessibility.Internal or Accessibility.ProtectedAndInternal)
                return false;
        }

        return true;
    }
}
