using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TerseSharp.Core.Impact.SurfaceSyntax;

namespace TerseSharp.Core.Impact;

internal static class SurfaceMembers
{
    public static void Compare(SyntaxList<MemberDeclarationSyntax> before, SyntaxList<MemberDeclarationSyntax> after, SurfaceScope scope, SurfaceDelta delta)
    {
        var shared = Math.Min(before.Count, after.Count);
        var start = 0;

        while (start < shared && IsSettled(before[start], after[start], scope, delta))
            start++;

        var end = 0;

        while (end < shared - start && IsSettled(before[^(end + 1)], after[^(end + 1)], scope, delta))
            end++;

        Middle([.. before.Skip(start).Take(before.Count - start - end)], [.. after.Skip(start).Take(after.Count - start - end)], scope, delta);
    }

    private static void Middle(MemberDeclarationSyntax[] before, MemberDeclarationSyntax[] after, SurfaceScope scope, SurfaceDelta delta)
    {
        if (scope.InStruct && (Array.Exists(before, Stores) || Array.Exists(after, Stores) || CapturedParameters.MayMove(scope.Container, before.Concat(after))))
            delta.Widen();

        HashSet<MemberDeclarationSyntax> met = [];

        foreach (var gone in before)
        {
            if (Array.Find(after, arrived => !met.Contains(arrived) && IsSettled(gone, arrived, scope, delta)) is { } match)
                met.Add(match);
            else
                Observe(new(gone, After: null), scope, delta, after);
        }

        foreach (var arrived in after.Where(arrived => !met.Contains(arrived)))
            Observe(new(Before: null, arrived), scope, delta, before);
    }

    private static void Observe(ChangedMember changed, SurfaceScope scope, SurfaceDelta delta, MemberDeclarationSyntax[] others)
    {
        if ((changed.After ?? changed.Before) is not { } member)
            return;

        if (member is not BaseNamespaceDeclarationSyntax space)
        {
            if (IsReshaped(member, others))
                delta.Widen();

            delta.Members.Add(changed);
            SurfaceLeaf.Observe(member, scope, delta, IsTwinned(member, others));
            return;
        }

        delta.Declare();
        delta.Spaces.Add(AlteredNames.Path(space));

        foreach (var held in space.Members)
            Observe(changed.After is null ? new(held, After: null) : new(Before: null, held), scope.Within(space), delta, []);
    }

    private static bool IsReshaped(MemberDeclarationSyntax member, MemberDeclarationSyntax[] others) =>
        IsType(member) && Array.Exists(others, other => IsType(other) && Names(member).SequenceEqual(Names(other), StringComparer.Ordinal));

    private static bool IsType(MemberDeclarationSyntax member) => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax;

    private static bool IsTwinned(MemberDeclarationSyntax member, MemberDeclarationSyntax[] others) =>
        Array.Exists(others, other => other.RawKind == member.RawKind && Names(member).Intersect(Names(other), StringComparer.Ordinal).Any());

    private static bool IsSettled(MemberDeclarationSyntax before, MemberDeclarationSyntax after, SurfaceScope scope, SurfaceDelta delta)
    {
        if (before.IsIncrementallyIdenticalTo(after))
            return true;

        if (IsContainer(before))
            return IsPaired(before, after, scope, delta);

        if (!SyntaxFactory.AreEquivalent(before, after, topLevel: true))
            return false;

        if (!SyntaxFactory.AreEquivalent(before, after))
            Rebodied(new(before, after) { InBodyOnly = true }, scope, delta);

        return true;
    }

    private static void Rebodied(ChangedMember body, SurfaceScope scope, SurfaceDelta delta)
    {
        delta.Members.Add(body);

        if (scope.InStruct && (Stores(body.Before) || Stores(body.After) || CapturedParameters.MayMove(scope.Container, [body.Before, body.After])))
            delta.Widen();
    }

    private static bool IsPaired(MemberDeclarationSyntax before, MemberDeclarationSyntax after, SurfaceScope scope, SurfaceDelta delta)
    {
        if (before.RawKind != after.RawKind || !string.Equals(Key(before), Key(after), StringComparison.Ordinal))
            return false;

        switch (before, after)
        {
            case (BaseNamespaceDeclarationSyntax old, BaseNamespaceDeclarationSyntax edited):
                SurfaceHeaders.Spaces(old, edited, delta);
                Compare(old.Members, edited.Members, scope.Within(edited), delta);
                break;
            case (EnumDeclarationSyntax old, EnumDeclarationSyntax edited):
                SurfaceHeaders.Values(old, edited, scope, delta);
                break;
            case (ExtensionBlockDeclarationSyntax, _):
                Extended(before, after, delta);
                break;
            case (TypeDeclarationSyntax old, TypeDeclarationSyntax edited):
                SurfaceHeaders.Types(old, edited, scope, delta);
                Compare(old.Members, edited.Members, scope.Within(edited), delta);
                break;
        }

        return true;
    }

    private static void Extended(MemberDeclarationSyntax before, MemberDeclarationSyntax after, SurfaceDelta delta)
    {
        if (!SyntaxFactory.AreEquivalent(before, after))
            delta.Widen();
    }
}
