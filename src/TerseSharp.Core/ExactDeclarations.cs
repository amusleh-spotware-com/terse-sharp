using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class ExactDeclarations(LoadedWorkspace workspace, string name)
{
    private static readonly string[] TopLevel = ["Program", "Main"];

    private readonly DeclarationWalk walk = new(declared => string.Equals(declared, name, StringComparison.Ordinal));

    public async Task<NamedDeclarations?> FindAsync(int cap, CancellationToken cancellationToken)
    {
        var solution = workspace.Solution;

        if (TopLevel.Contains(name, StringComparer.Ordinal) || !solution.Projects.All(static project => project.Language is LanguageNames.CSharp))
            return null;

        var words = await workspace.Indexes.Words.OfAsync(solution, cancellationToken).ConfigureAwait(false);
        var wanted = words.Table.Named(name);
        var holding = solution.Projects.SelectMany(project => words.Holding(project.Id, wanted)).Select(solution.GetDocument).OfType<Document>();
        var found = await LocatedAsync(holding, words.Table, wanted, cancellationToken).ConfigureAwait(false);

        if (Least(found) > cap)
            return new(found, IsSaturated: true);

        return new(found is [] ? [] : [.. found, .. await GeneratedAsync(found, wanted, cancellationToken).ConfigureAwait(false)], IsSaturated: false);
    }

    private static int Least(Located[] found) => found.GroupBy(static located => located.Document.Project.Id).Sum(static project => new LocatedMatches([.. project]).Count(null).Least);

    private async Task<Located[]> GeneratedAsync(Located[] found, WordSet wanted, CancellationToken cancellationToken)
    {
        Project[] declaring = [.. found.Select(static located => located.Document.Project).DistinctBy(static project => project.Id)];
        var documents = await workspace.Indexes.Generated.ReadAsync(workspace.Solution, declaring, cancellationToken).ConfigureAwait(false);
        var generated = declaring.SelectMany(project => documents.Holding(project, wanted)).Where(static document => document is SourceGeneratedDocument);

        return await LocatedAsync(generated, documents.Table, wanted, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Located[]> LocatedAsync(IEnumerable<Document> documents, WordTable table, WordSet wanted, CancellationToken cancellationToken)
    {
        List<Located> found = [];

        foreach (var document in documents)
        {
            if (await IsDeclaringAsync(document, table, wanted, cancellationToken).ConfigureAwait(false) && await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root)
                found.AddRange(walk.In(root).Where(static declaration => !declaration.IsExplicit).Select(declaration => new Located(document, declaration)));
        }

        return [.. found];
    }

    private async Task<bool> IsDeclaringAsync(Document document, WordTable table, WordSet wanted, CancellationToken cancellationToken)
    {
        var declared = (await workspace.Indexes.Words.Written.OfAsync(document, cancellationToken).ConfigureAwait(false)).Ids;

        return wanted.Meets(declared) || Array.Exists(declared, id => !wanted.Knows(id) && string.Equals(table[id], name, StringComparison.Ordinal));
    }
}
