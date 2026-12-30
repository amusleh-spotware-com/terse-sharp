using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core;

internal readonly record struct InactiveName(string Name, int Position, int Line)
{
    public int Arguments { get; init; }
}

internal sealed class InactiveIndex
{
    private readonly ConcurrentDictionary<DocumentId, Entry> entries = new();

    public async ValueTask<InactiveName[]> NamesAsync(Document document, CancellationToken cancellationToken)
    {
        var version = await document.GetTextVersionAsync(cancellationToken).ConfigureAwait(false);
        var options = document.Project.ParseOptions;

        if (entries.TryGetValue(document.Id, out var known) && known.Version == version && Equals(known.Options, options))
            return known.Names;

        var names = await ReadAsync(document, cancellationToken).ConfigureAwait(false);

        entries[document.Id] = new Entry(version, options, names);

        return names;
    }

    private static async Task<InactiveName[]> ReadAsync(Document document, CancellationToken cancellationToken)
    {
        var text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);

        return HasCondition(text.ToString()) && await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is { } root
            ? [.. Names(root), .. NamelessUses.Inactive(root)]
            : [];
    }

    internal static bool HasCondition(ReadOnlySpan<char> text) =>
        text.Contains("#if", StringComparison.Ordinal) || text.Contains("# if", StringComparison.Ordinal);

    internal static InactiveName[] Names(SyntaxNode root)
    {
        var lines = root.SyntaxTree.GetText().Lines;

        return
        [
            .. root.DescendantTrivia(static node => node.ContainsDirectives)
                .Where(static trivia => trivia.IsKind(SyntaxKind.DisabledTextTrivia))
                .SelectMany(static trivia => SyntaxFactory.ParseTokens(trivia.ToString(), initialTokenPosition: trivia.SpanStart))
                .SelectMany(static token => Identifiers(token, 0))
                .Select(found => new InactiveName(found.Name, found.Position, lines.GetLineFromPosition(found.Position).LineNumber + 1)),
        ];
    }

    private static IEnumerable<Identified> Identifiers(SyntaxToken token, int offset) => token.Kind() switch
    {
        SyntaxKind.IdentifierToken => [new(token.ValueText, offset + token.SpanStart)],
        SyntaxKind.InterpolatedStringToken => SyntaxFactory.ParseExpression(token.Text)
            .DescendantTokens()
            .SelectMany(inner => Identifiers(inner, offset + token.SpanStart)),
        _ => [],
    };

    private readonly record struct Identified(string Name, int Position);

    private sealed record Entry(VersionStamp Version, ParseOptions? Options, InactiveName[] Names);
}
