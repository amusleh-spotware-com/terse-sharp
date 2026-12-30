using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed record FileScope(Project Project, Compilation Compilation, ImmutableArray<SyntaxTree> Trees, bool IsWhole)
{
    private const int MostTrees = 16;

    public static FileScope Whole(Project project, Compilation compilation) =>
        new(project, compilation, [.. compilation.SyntaxTrees], IsWhole: true);

    public static async Task<FileScope> OfAsync(Project project, Compilation compilation, IReadOnlySet<string>? files, CancellationToken cancellationToken)
    {
        if (files is null || !files.All(file => IsWritten(project.Solution, file)))
            return Whole(project, compilation);

        var trees = ImmutableArray.CreateBuilder<SyntaxTree>();

        foreach (var document in Selected(project, files))
        {
            if (await document.GetSyntaxTreeAsync(cancellationToken).ConfigureAwait(false) is not { } tree || !compilation.ContainsSyntaxTree(tree) || trees.Count == MostTrees)
                return Whole(project, compilation);

            trees.Add(tree);
        }

        return new(project, compilation, trees.DrainToImmutable(), IsWhole: false);
    }

    private static bool IsWritten(Solution solution, string file) =>
        solution.GetDocumentIdsWithFilePath(file) is { IsEmpty: false } ids && ids.All(id => solution.GetDocument(id) is not null);

    private static IEnumerable<Document> Selected(Project project, IReadOnlySet<string> files)
    {
        foreach (var document in project.Documents)
        {
            if (document.FilePath is { Length: > 0 } path && files.Contains(Path.GetFullPath(path)))
                yield return document;
        }
    }
}
