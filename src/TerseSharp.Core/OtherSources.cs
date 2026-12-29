using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

internal static class OtherSources
{
    public static async Task<Solution> OfAsync(Solution loaded, EvaluatedProject[] reached, CancellationToken cancellationToken)
    {
        var other = loaded;

        foreach (var evaluated in reached)
        {
            var symbols = OtherConfiguration.Symbols(evaluated);
            var files = Chooses(evaluated) ? await FilesAsync(evaluated, cancellationToken).ConfigureAwait(false) : new([], []);

            if (files.Differ || await SplitAsync(evaluated.Project, symbols, cancellationToken).ConfigureAwait(false))
                other = await WithFilesAsync(OtherConfiguration.With(other, evaluated.Project, symbols), evaluated.Project.Id, files, cancellationToken).ConfigureAwait(false);
        }

        return other;
    }

    private static bool Chooses(EvaluatedProject evaluated) =>
        evaluated.Loaded.ChoosesFiles || evaluated.Other.ChoosesFiles || !evaluated.Loaded.Choices.SequenceEqual(evaluated.Other.Choices, PathBoundary.Comparer);

    private static async Task<ChosenFiles> FilesAsync(EvaluatedProject evaluated, CancellationToken cancellationToken)
    {
        var files = await Task.Run(() => DefinedConstants.Files([evaluated.Loaded.Build, evaluated.Other.Build]), cancellationToken).ConfigureAwait(false);

        return new([.. files[0].Except(files[1], PathBoundary.Comparer)], [.. files[1].Except(files[0], PathBoundary.Comparer)]);
    }

    private static async Task<bool> SplitAsync(Project project, string[] symbols, CancellationToken cancellationToken)
    {
        string[] loaded = [.. project.ParseOptions?.PreprocessorSymbolNames ?? []];
        string[] differing = [.. loaded.Except(symbols, StringComparer.Ordinal), .. symbols.Except(loaded, StringComparer.Ordinal)];

        foreach (var document in project.Documents)
        {
            if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { ContainsDirectives: true } root && Tests(root, differing))
                return true;
        }

        return false;
    }

    private static bool Tests(SyntaxNode root, string[] symbols) => root
        .DescendantNodes(static node => node.ContainsDirectives, descendIntoTrivia: true)
        .OfType<ConditionalDirectiveTriviaSyntax>()
        .SelectMany(static directive => directive.Condition.DescendantNodesAndSelf())
        .Any(node => node is IdentifierNameSyntax name && symbols.Contains(name.Identifier.ValueText, StringComparer.Ordinal));

    private static async Task<Solution> WithFilesAsync(Solution other, ProjectId project, ChosenFiles files, CancellationToken cancellationToken)
    {
        var solution = other.RemoveDocuments([.. files.Omitted.SelectMany(path => Held(other, project, path))]);

        foreach (var path in files.Added.Where(path => !Held(other, project, path).Any()))
        {
            var text = SourceText.From(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));

            solution = solution.AddDocument(DocumentId.CreateNewId(project), Path.GetFileName(path), text, filePath: path);
        }

        return solution;
    }

    private static IEnumerable<DocumentId> Held(Solution solution, ProjectId project, string path) =>
        solution.GetDocumentIdsWithFilePath(path).Where(id => id.ProjectId == project);

    private readonly record struct ChosenFiles(string[] Omitted, string[] Added)
    {
        public bool Differ => Omitted is not [] || Added is not [];
    }
}
