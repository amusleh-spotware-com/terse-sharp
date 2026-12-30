using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TerseSharp.Core.Impact.SurfaceSyntax;

namespace TerseSharp.Core.Impact;

internal readonly record struct JudgedTrees(SyntaxTree[] Before, SyntaxTree[] After);

internal static class ConfinedChange
{
    private const string UnusedImport = "CS8019";
    private const string EntryPoint = "Main";

    public static JudgedTrees? Judged(BaselinePair baseline, SurfaceDelta delta, JudgedTrees changed, CancellationToken cancellationToken)
    {
        if (delta.Names.Contains(EntryPoint) || IsWatched(baseline.After, changed) || !FieldUses.AreKept(delta.Members, baseline, changed, cancellationToken))
            return null;

        var parts = delta.Members
            .SelectMany(member => Parts(member.After, baseline.After, cancellationToken).Concat(Parts(member.Before, baseline.Before, cancellationToken)))
            .Distinct()
            .Where(tree => !changed.Before.Contains(tree) && !changed.After.Contains(tree))
            .ToArray();

        return new([.. changed.Before, .. parts], [.. changed.After, .. parts]);
    }

    private static bool IsWatched(Compilation compilation, JudgedTrees changed) =>
        changed.Before.Concat(changed.After).Any(tree => IsWatched(tree) || Raises(compilation, tree));

    private static bool IsWatched(SyntaxTree tree) =>
        FieldPragmas.Hides(tree.GetRoot())
        || (tree.GetRoot() is CompilationUnitSyntax { Members: var members } && members.Any(static member => member is GlobalStatementSyntax));

    private static bool Raises(Compilation compilation, SyntaxTree tree) =>
        IsRaised(compilation.Options.SpecificDiagnosticOptions.GetValueOrDefault(UnusedImport))
        || (compilation.Options.SyntaxTreeOptionsProvider is { } provider && provider.TryGetDiagnosticValue(tree, UnusedImport, CancellationToken.None, out var severity) && IsRaised(severity));

    private static bool IsRaised(ReportDiagnostic severity) => severity is ReportDiagnostic.Error or ReportDiagnostic.Warn or ReportDiagnostic.Info;

    private static IEnumerable<SyntaxTree> Parts(SyntaxNode? member, Compilation compilation, CancellationToken cancellationToken) => (member?.Ancestors() ?? [])
        .OfType<TypeDeclarationSyntax>()
        .Where(IsPartial)
        .SelectMany(type => compilation.GetSemanticModel(type.SyntaxTree).GetDeclaredSymbol(type, cancellationToken)?.DeclaringSyntaxReferences ?? [])
        .Select(static reference => reference.SyntaxTree);
}
