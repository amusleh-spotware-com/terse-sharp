using Microsoft.Build.Evaluation;

namespace TerseSharp.Core;

internal sealed record EvaluationInputs(string[] Paths, FileProof[] Proofs)
{
    private static readonly string[] Inherited = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"];

    public bool AreRead => IsTold && Proofs.AsSpan(0, Read).IndexOf(FileProof.Unproven) < 0;

    private int Read { get; init; }

    private bool IsTold { get; init; }

    public static EvaluationInputs Of(string root, Project project)
    {
        string[] read = [.. project.Imports.Select(static import => import.ImportedProject.FullPath).Prepend(project.FullPath).Distinct(PathBoundary.Comparer)];
        var skipped = SkippedImports.Of(root, project);
        string[] paths = [.. read, .. Ancestors(project.DirectoryPath).SelectMany(static folder => Inherited.Select(name => Path.Join(folder, name))), .. skipped ?? []];

        return new(paths, Array.ConvertAll(paths, FileProof.Of)) { Read = read.Length, IsTold = skipped is not null };
    }

    public bool AreSettled(string root, DateTimeOffset moment)
    {
        for (var index = 0; index < Paths.Length; index++)
        {
            if (Proofs[index].IsProven && !Proofs[index].IsSettledBefore(moment) && !PathBoundary.Contains(root, Paths[index]))
                return false;
        }

        return true;
    }

    public bool AreSame()
    {
        for (var index = 0; index < Paths.Length; index++)
        {
            if (FileProof.Of(Paths[index]) != Proofs[index])
                return false;
        }

        return true;
    }

    private static IEnumerable<string> Ancestors(string folder)
    {
        for (var current = folder; current is { Length: > 0 }; current = Path.GetDirectoryName(current))
            yield return current;
    }
}
