using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TerseSharp.Core.DeclaredNameMask;

namespace TerseSharp.Core;

public readonly record struct IndexedProjects(Project[] Searched, Project[] Generating);

public static class DeclaredNameIndex
{
    private static readonly ulong Constructor = OfName(".cctor");

    private static readonly ulong[] ConstructorNames = [Constructor];

    private static readonly ulong[] EnumNames = [OfName("value__")];

    private static readonly ulong[] DelegateNames = [Constructor, OfName("Invoke"), OfName("BeginInvoke"), OfName("EndInvoke")];

    private static readonly ulong[] RecordNames =
    [
        Constructor, OfName("EqualityContract"), OfName("PrintMembers"), OfName("ToString"), OfName("GetHashCode"),
        OfName("Equals"), OfName("op_Equality"), OfName("op_Inequality"), OfName("<Clone>$"), OfName("Deconstruct"),
    ];

    private static readonly ulong Finalizer = OfName("Finalize");

    private static readonly ulong Indexer = OfName("this[]Item");

    private static readonly ulong TopLevel = OfName("Program<Main>$");

    internal static async Task<IndexedProjects> PartitionAsync(DocumentIndex index, Project[] projects, string query, CancellationToken cancellationToken)
    {
        var wanted = Pattern(query);
        var judged = Array.FindAll(projects, project => Judged(project, wanted));
        var facts = await index.FactsAsync(judged, cancellationToken).ConfigureAwait(false);
        var skipped = Array.FindAll(judged, project => !facts[project.Id].Any(document => document.Declares(wanted)));

        return new IndexedProjects(
            [.. projects.Except(skipped)],
            Array.FindAll(skipped, project => index.Generates(project, facts[project.Id])));
    }

    public static bool Declares(SyntaxNode root, string query) => Pattern(query) is var wanted && (wanted is 0 || DocumentFacts.From(root).Declares(wanted));

    internal static bool Container(SyntaxNode node) =>
        node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax or EnumDeclarationSyntax;

    internal static void Collect(SyntaxNode node, HashSet<ulong> names)
    {
        names.UnionWith(Synthesized(node));
        names.UnionWith(Written(node));
    }

    private static bool Judged(Project project, ulong wanted) =>
        wanted is not 0 && project.Language is LanguageNames.CSharp && !project.TryGetCompilation(out _);

    private static ulong[] Synthesized(SyntaxNode node) => node switch
    {
        RecordDeclarationSyntax => RecordNames,
        TypeDeclarationSyntax => ConstructorNames,
        DelegateDeclarationSyntax => DelegateNames,
        EnumDeclarationSyntax => EnumNames,
        _ => [],
    };

    private static IEnumerable<ulong> Written(SyntaxNode node) => node switch
    {
        TypeDeclarationSyntax { ParameterList: { } parameters } type => parameters.Parameters.Select(static parameter => Token(parameter.Identifier)).Prepend(Token(type.Identifier)),
        BaseTypeDeclarationSyntax type => [Token(type.Identifier)],
        DelegateDeclarationSyntax type => [Token(type.Identifier)],
        BaseFieldDeclarationSyntax field => field.Declaration.Variables.Select(static variable => Token(variable.Identifier)),
        _ => [Named(node)],
    };

    private static ulong Named(SyntaxNode node) => node switch
    {
        BaseNamespaceDeclarationSyntax space => Tokens(space.Name),
        EnumMemberDeclarationSyntax member => Token(member.Identifier),
        MethodDeclarationSyntax method => Token(method.Identifier) | Tokens(method.ExplicitInterfaceSpecifier?.Name),
        PropertyDeclarationSyntax property => Token(property.Identifier) | Tokens(property.ExplicitInterfaceSpecifier?.Name),
        EventDeclarationSyntax declaredEvent => Token(declaredEvent.Identifier) | Tokens(declaredEvent.ExplicitInterfaceSpecifier?.Name),
        IndexerDeclarationSyntax indexer => Indexer | Tokens(indexer.ExplicitInterfaceSpecifier?.Name),
        ConstructorDeclarationSyntax => Constructor,
        DestructorDeclarationSyntax => Finalizer,
        GlobalStatementSyntax => TopLevel,
        MemberDeclarationSyntax => Everything,
        _ => 0,
    };
}
