using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core;

internal static class ForeignGenerators
{
    private const string SdkFolder = "Sdks";
    private const string TargetingPack = ".App.Ref";

    private static readonly ConditionalWeakTable<IReadOnlyList<AnalyzerReference>, StrongBox<bool>> Judged = [];

    public static bool AreIn(Project project) =>
        Judged.GetValue(project.AnalyzerReferences, static references => new(references.Any(static reference => !IsShippedWithTheSdk(reference.FullPath) && !reference.GetGenerators(LanguageNames.CSharp).IsEmpty))).Value;

    internal static bool IsShippedWithTheSdk(ReadOnlySpan<char> path)
    {
        foreach (var range in path.SplitAny('/', '\\'))
        {
            if (path[range] is var folder && (folder.Equals(SdkFolder, StringComparison.OrdinalIgnoreCase) || folder.EndsWith(TargetingPack, StringComparison.OrdinalIgnoreCase)))
                return true;
        }

        return false;
    }
}
