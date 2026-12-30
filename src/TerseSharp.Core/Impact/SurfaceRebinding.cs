using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TerseSharp.Core.Impact.SurfaceSyntax;

namespace TerseSharp.Core.Impact;

internal sealed class SurfaceRebinding(SurfaceDelta delta, SurfaceReach reach)
{
    private readonly FrozenSet<string> names = delta.Rebound.ToFrozenSet(StringComparer.Ordinal);
    private readonly HashSet<SyntaxNode> written = [.. delta.Members.Where(static member => !member.InBodyOnly).SelectMany(static member => new SyntaxNode?[] { member.Before, member.After }).OfType<SyntaxNode>()];

    public void Bind(IEnumerable<SyntaxNode> moved)
    {
        foreach (var name in moved)
            Bind(name);
    }

    public void Follow(IEnumerable<SyntaxNode> roots)
    {
        foreach (var name in roots.SelectMany(SurfaceNames.Written).Where(name => names.Contains(name.Identifier.ValueText)))
            Bind(name);
    }

    private void Bind(SyntaxNode name)
    {
        if (name.AncestorsAndSelf().Any(written.Contains))
            return;

        var holder = name.AncestorsAndSelf().FirstOrDefault(static node => node is UsingDirectiveSyntax or MemberDeclarationSyntax);

        if (holder is MemberDeclarationSyntax member)
            Declare(member, name);
        else if (holder is not UsingDirectiveSyntax directive || !SurfaceComparison.IsPlain(directive))
            delta.Widen();
    }

    private void Declare(MemberDeclarationSyntax member, SyntaxNode name)
    {
        if (!IsContainer(member))
            SurfaceLeaf.Observe(member, ScopeOf(member), delta, twinned: true);
        else if (member is not BaseNamespaceDeclarationSyntax)
            Head(member, inherits: name.FirstAncestorOrSelf<BaseListSyntax>() is not null);
    }

    private void Head(MemberDeclarationSyntax container, bool inherits)
    {
        delta.Declare();

        if (inherits || container is not TypeDeclarationSyntax type || !SurfaceHeaders.IsHiddenClass(type, ScopeOf(container)))
            delta.Widen();
    }

    private SurfaceScope ScopeOf(MemberDeclarationSyntax member) => member
        .Ancestors()
        .OfType<MemberDeclarationSyntax>()
        .Reverse()
        .Aggregate(new SurfaceScope(Container: null, Hidden: false, reach), static (scope, container) => scope.Within(container));
}
