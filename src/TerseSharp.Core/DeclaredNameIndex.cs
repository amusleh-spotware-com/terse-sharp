using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static TerseSharp.Core.DeclaredNameMask;

namespace TerseSharp.Core;

public readonly record struct IndexedProjects(Project[] Searched, Project[] Skipped);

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

    public static async Task<IndexedProjects> PartitionAsync(Project[] projects, string query, CancellationToken cancellationToken)
    {
        var wanted = Pattern(query);
        var admitted = new bool[projects.Length];

        await Parallel.ForEachAsync(
            Enumerable.Range(0, projects.Length),
            ParallelWork.Options(cancellationToken),
            async (index, token) => admitted[index] = await AdmitsAsync(projects[index], wanted, token).ConfigureAwait(false)).ConfigureAwait(false);

        return new IndexedProjects(
            [.. projects.Where((_, index) => admitted[index])],
            [.. projects.Where((_, index) => !admitted[index])]);
    }

    public static bool Declares(SyntaxNode root, string query) => Holds(root, Pattern(query));

    private static async ValueTask<bool> AdmitsAsync(Project project, ulong wanted, CancellationToken cancellationToken)
    {
        if (wanted is 0 || project.Language is not LanguageNames.CSharp || project.TryGetCompilation(out _))
            return true;

        foreach (var document in project.Documents)
        {
            var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);

            if (root is null || Holds(root, wanted))
                return true;
        }

        return false;
    }

    private static bool Holds(SyntaxNode root, ulong wanted)
    {
        foreach (var node in root.DescendantNodes(Container))
        {
            if (Matches(node, wanted))
                return true;
        }

        return false;
    }

    private static bool Container(SyntaxNode node) =>
        node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax or EnumDeclarationSyntax;

    private static bool Matches(SyntaxNode node, ulong wanted) => node switch
    {
        TypeDeclarationSyntax type => Typed(type, wanted),
        DelegateDeclarationSyntax type => Covers(Token(type.Identifier), wanted) || AnyCovers(DelegateNames, wanted),
        EnumDeclarationSyntax type => Covers(Token(type.Identifier), wanted) || AnyCovers(EnumNames, wanted),
        BaseFieldDeclarationSyntax field => Fields(field.Declaration, wanted),
        _ => Covers(Named(node), wanted),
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

    private static bool Typed(TypeDeclarationSyntax type, ulong wanted) =>
        Covers(Token(type.Identifier), wanted)
        || AnyCovers(type is RecordDeclarationSyntax ? RecordNames : ConstructorNames, wanted)
        || Parameters(type.ParameterList, wanted);

    private static bool Parameters(ParameterListSyntax? parameters, ulong wanted)
    {
        if (parameters is null)
            return false;

        foreach (var parameter in parameters.Parameters)
        {
            if (Covers(Token(parameter.Identifier), wanted))
                return true;
        }

        return false;
    }

    private static bool Fields(VariableDeclarationSyntax declaration, ulong wanted)
    {
        foreach (var variable in declaration.Variables)
        {
            if (Covers(Token(variable.Identifier), wanted))
                return true;
        }

        return false;
    }
}
