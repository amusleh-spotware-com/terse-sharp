using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.Impact;

internal static class PlacelessFindings
{
    private const string EntryPoint = "Main";
    private const string Compliance = "CLSCompliantAttribute";

    private static readonly FrozenSet<string> OfReferences = FrozenSet.Create(StringComparer.Ordinal, "CS1700", "CS1701", "CS1702", "CS1705", "CS8002", "CS8009", "CS8010", "CS8012", "CS8021", "CS8033", "CS8034");

    public static bool MayMove(BaselinePair baseline, SurfaceDelta delta, JudgedTrees changed) =>
        baseline.Reported.Any(IsPlaceless)
        || (delta.Arrivals.Count > 0 && IsCompliant(baseline.After))
        || (delta.Declared && IsStarted(baseline.After) && changed.Before.Concat(changed.After).Any(Starts));

    private static bool IsPlaceless(Diagnostic diagnostic) => diagnostic.Location.SourceTree is null && !OfReferences.Contains(diagnostic.Id);

    private static bool IsCompliant(Compilation compilation) =>
        compilation.Assembly.GetAttributes().Any(static attribute => attribute.AttributeClass?.Name is Compliance);

    private static bool IsStarted(Compilation compilation) =>
        compilation.Options.OutputKind is OutputKind.ConsoleApplication or OutputKind.WindowsApplication or OutputKind.WindowsRuntimeApplication;

    private static bool Starts(SyntaxTree tree) => tree.GetRoot().DescendantNodes(DeclaredNameIndex.Container).Any(static node =>
        node is GlobalStatementSyntax or MethodDeclarationSyntax { Identifier.ValueText: EntryPoint });
}
