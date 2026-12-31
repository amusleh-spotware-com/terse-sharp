using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class ConstructedApart
{
    public static bool AreUntouched(SurfaceDelta delta, BaselinePair pair, JudgedTrees trees, CancellationToken cancellationToken)
    {
        if (!IsPlain(delta) || IsJudgedAsOne(pair.Before, trees.Before, cancellationToken) || IsJudgedAsOne(pair.After, trees.After, cancellationToken))
            return false;

        HashSet<string> names = [with(StringComparer.Ordinal), .. delta.Names, .. delta.Members.SelectMany(Named)];

        return !trees.Before.Concat(trees.After).Distinct().Any(tree => IsNamedWhereItIsBuilt(tree.GetRoot(cancellationToken), names));
    }

    private static bool IsPlain(SurfaceDelta delta) =>
        delta is { Everything: false, Creations: false, Imported: false, Arrivals: [], Captures: [], Spaces.Count: 0 }
        && delta.Members.TrueForAll(static member => member.InBodyOnly || (IsMethod(member.Before) && IsMethod(member.After)));

    private static bool IsMethod(MemberDeclarationSyntax? member) => member is null or MethodDeclarationSyntax;

    private static bool IsJudgedAsOne(Compilation compilation, SyntaxTree[] trees, CancellationToken cancellationToken) =>
        compilation.Options.MainTypeName is not null
        || WholeOnly.IsCompliant(compilation)
        || Array.Exists(trees, tree => WholeOnly.NeedsOthers(compilation.GetSemanticModel(tree), cancellationToken, splits: false));

    private static IEnumerable<string> Named(ChangedMember member) =>
        member.InBodyOnly ? [] : new[] { member.Before, member.After }.OfType<MemberDeclarationSyntax>().SelectMany(SurfaceSyntax.Names);

    private static bool IsNamedWhereItIsBuilt(SyntaxNode root, HashSet<string> names) => root
        .DescendantNodes()
        .OfType<TypeDeclarationSyntax>()
        .Where(SurfaceSyntax.IsPartial)
        .SelectMany(static type => type.ChildNodes().Where(IsBuilding))
        .SelectMany(static part => part.DescendantTokens())
        .Any(token => names.Contains(token.ValueText));

    private static bool IsBuilding(SyntaxNode part) => part is ConstructorDeclarationSyntax or BaseFieldDeclarationSyntax or PropertyDeclarationSyntax or ParameterListSyntax or BaseListSyntax;
}
