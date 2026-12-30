using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal readonly record struct ExplicitName(string Interface, string Name);

internal readonly record struct DeclaredWords(int[] Ids, ExplicitName[] Explicit)
{
    public static readonly DeclaredWords None = new([], []);
}

internal sealed class WrittenNames(WordTable table)
{
    private const string Indexer = "this";
    private readonly ConcurrentDictionary<DocumentId, Entry> entries = new();

    public int Count => entries.Count;

    public async ValueTask<DeclaredWords> OfAsync(Document document, CancellationToken cancellationToken)
    {
        var version = await document.GetTextVersionAsync(cancellationToken).ConfigureAwait(false);
        var options = document.Project.ParseOptions;

        if (entries.TryGetValue(document.Id, out var known) && known.Version == version && Equals(known.Options, options))
            return known.Names;

        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        var names = root is null ? DeclaredWords.None : Read(root);

        entries[document.Id] = new Entry(version, options, names);

        return names;
    }

    public void Keep(Solution solution)
    {
        foreach (var document in entries.Keys.Where(document => !solution.ContainsDocument(document)))
            entries.TryRemove(document, out _);
    }

    private DeclaredWords Read(SyntaxNode root)
    {
        var declared = new DeclarationWalk(static _ => true).In(root);
        HashSet<int> names = [with(declared.Count)];

        foreach (var declaration in declared)
            names.Add(table.Id(declaration.Name is WrittenDeclaration.Indexer ? Indexer : declaration.Name));

        int[] ids = [.. names];
        Array.Sort(ids);

        return new(ids, [.. declared.FindAll(static declaration => declaration.IsExplicit).Select(static declaration => new ExplicitName(declaration.Interface, declaration.Name))]);
    }

    private sealed record Entry(VersionStamp Version, ParseOptions? Options, DeclaredWords Names);
}
