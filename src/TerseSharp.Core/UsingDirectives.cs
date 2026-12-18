using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.Core;

public static class UsingDirectives
{
    public static SyntaxNode Ensured(SyntaxNode root, ImmutableArray<string> usings)
    {
        if (usings.IsDefaultOrEmpty || root is not CompilationUnitSyntax unit)
            return root;

        var current = unit;

        foreach (var requested in usings)
        {
            if (IsNamespace(requested) && !Declares(current, requested.Trim()))
                current = Added(current, Directive(requested.Trim()));
        }

        return current;
    }

    private static CompilationUnitSyntax Added(CompilationUnitSyntax unit, UsingDirectiveSyntax directive) =>
        unit.Usings.Count is 0
            ? Headed(unit, directive)
            : unit.WithUsings(Inserted(unit.Usings, directive));

    private static CompilationUnitSyntax Headed(CompilationUnitSyntax unit, UsingDirectiveSyntax directive)
    {
        if (unit.Members is not [var first, ..] || !Transferable(first.GetLeadingTrivia()))
            return unit.WithUsings(SyntaxFactory.SingletonList(directive));

        return unit
            .WithMembers(unit.Members.Replace(first, first.WithLeadingTrivia()))
            .WithUsings(SyntaxFactory.SingletonList(directive.WithLeadingTrivia(first.GetLeadingTrivia())));
    }

    private static bool Transferable(SyntaxTriviaList trivia)
    {
        foreach (var item in trivia)
        {
            if (item.IsDirective)
                return false;
        }

        return true;
    }

    public static bool IsNamespace(ReadOnlySpan<char> name)
    {
        var trimmed = name.Trim();

        if (trimmed.IsEmpty)
            return false;

        foreach (var segment in trimmed.Split('.'))
        {
            if (!IsIdentifier(trimmed[segment]))
                return false;
        }

        return true;
    }

    private static bool IsIdentifier(ReadOnlySpan<char> segment)
    {
        if (segment.IsEmpty || !(char.IsLetter(segment[0]) || segment[0] is '_' or '@'))
            return false;

        foreach (var character in segment)
        {
            if (!char.IsLetterOrDigit(character) && character is not ('_' or '@'))
                return false;
        }

        return true;
    }

    private static bool Declares(CompilationUnitSyntax unit, string name)
    {
        foreach (var directive in unit.Usings)
        {
            if (string.Equals(Named(directive), name, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static SyntaxList<UsingDirectiveSyntax> Inserted(SyntaxList<UsingDirectiveSyntax> usings, UsingDirectiveSyntax directive)
    {
        var at = Position(usings, directive);

        if (at > 0)
            return usings.Insert(at, directive);

        var first = usings[0];

        return Transferable(first.GetLeadingTrivia())
            ? usings.Replace(first, first.WithLeadingTrivia()).Insert(0, directive.WithLeadingTrivia(first.GetLeadingTrivia()))
            : usings.Insert(1, directive);
    }

    private static int Position(SyntaxList<UsingDirectiveSyntax> usings, UsingDirectiveSyntax directive)
    {
        for (var index = 0; index < usings.Count; index++)
        {
            if (Precedes(directive, usings[index]))
                return index;
        }

        return usings.Count;
    }

    private static bool Precedes(UsingDirectiveSyntax left, UsingDirectiveSyntax right) =>
        IsSystem(left) == IsSystem(right)
            ? string.CompareOrdinal(Named(left), Named(right)) < 0
            : IsSystem(left);

    private static UsingDirectiveSyntax Directive(string name) =>
        SyntaxFactory
            .UsingDirective(SyntaxFactory.ParseName(name))
            .WithTrailingTrivia(SyntaxFactory.ElasticCarriageReturnLineFeed)
            .WithAdditionalAnnotations(Formatter.Annotation);

    private static bool IsSystem(UsingDirectiveSyntax directive) =>
        Named(directive) is "System" || Named(directive).StartsWith("System.", StringComparison.Ordinal);

    private static string Named(UsingDirectiveSyntax directive) => directive.Name?.ToString() ?? string.Empty;

    public static async Task<ImmutableArray<string>> UnimportedAsync(Document document, ImmutableArray<string> usings, CancellationToken cancellationToken)
    {
        if (usings.IsDefaultOrEmpty || await document.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            return usings;

        var imported = await GlobalImportsAsync(compilation, cancellationToken).ConfigureAwait(false);
        var kept = ImmutableArray.CreateBuilder<string>(usings.Length);

        foreach (var requested in usings)
        {
            if (!imported.Contains(requested.Trim()))
                kept.Add(requested);
        }

        return kept.Count == usings.Length ? usings : kept.ToImmutable();
    }

    public static async Task<string> ImportedTextAsync(Document document, string text, ImmutableArray<string> usings, CancellationToken cancellationToken)
    {
        var edited = document.WithText(SourceText.From(text));
        var imports = await UnimportedAsync(edited, usings, cancellationToken).ConfigureAwait(false);
        var root = await edited.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

        if (imports.IsDefaultOrEmpty || root is null)
            return text;

        var ensured = Ensured(root, imports);

        if (ensured == root)
            return text;

        var formatted = await Formatter.FormatAsync(edited.WithSyntaxRoot(ensured), Formatter.Annotation, cancellationToken: cancellationToken).ConfigureAwait(false);

        return (await formatted.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();
    }

    private static async Task<HashSet<string>> GlobalImportsAsync(Compilation compilation, CancellationToken cancellationToken)
    {
        var imported = new HashSet<string>(StringComparer.Ordinal);

        foreach (var tree in compilation.SyntaxTrees)
        {
            if (await tree.GetRootAsync(cancellationToken).ConfigureAwait(false) is CompilationUnitSyntax unit)
                CollectGlobalImports(unit, imported);
        }

        return imported;
    }

    private static void CollectGlobalImports(CompilationUnitSyntax unit, HashSet<string> imported)
    {
        foreach (var directive in unit.Usings)
        {
            if (IsGlobalNamespaceImport(directive))
                imported.Add(WithoutGlobalAlias(Named(directive)).ToString());
        }
    }

    private static bool IsGlobalNamespaceImport(UsingDirectiveSyntax directive) =>
        directive.GlobalKeyword.IsKind(SyntaxKind.GlobalKeyword)
        && directive.Alias is null
        && !directive.StaticKeyword.IsKind(SyntaxKind.StaticKeyword);

    private static ReadOnlySpan<char> WithoutGlobalAlias(ReadOnlySpan<char> name) =>
        name.StartsWith("global::", StringComparison.Ordinal) ? name["global::".Length..] : name;
}
