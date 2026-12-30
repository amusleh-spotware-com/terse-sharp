using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal sealed class DeclarationWalk(Predicate<string> isWanted)
{
    private readonly List<WrittenDeclaration> found = [];

    public List<WrittenDeclaration> In(SyntaxNode root)
    {
        found.Clear();

        if (root is CompilationUnitSyntax unit)
            Read(unit.Members);
        else
            Read(root);

        return found;
    }

    public static List<WrittenDeclaration> Within(SyntaxNode type, Predicate<string> isWanted)
    {
        var walk = new DeclarationWalk(isWanted);

        walk.Read(type, isDeep: false);

        return walk.found;
    }

    private void Read(SyntaxList<MemberDeclarationSyntax> members)
    {
        foreach (var member in members)
            Read(member);
    }

    private void Read(SyntaxNode node)
    {
        Name(node);
        Read(node, isDeep: true);
    }

    private void Read(SyntaxNode node, bool isDeep)
    {
        var members = node switch
        {
            BaseNamespaceDeclarationSyntax space => space.Members,
            TypeDeclarationSyntax type => type.Members,
            _ => default,
        };

        foreach (var member in members)
        {
            if (isDeep)
                Read(member);
            else
                Name(member);
        }

        if (node is not EnumDeclarationSyntax values)
            return;

        foreach (var value in values.Members)
            Keep(value, value.Identifier.ValueText);
    }

    private void Name(SyntaxNode node)
    {
        switch (node)
        {
            case BaseNamespaceDeclarationSyntax space:
                Name(space);
                break;
            case BaseTypeDeclarationSyntax type:
                Name(type);
                break;
            case BaseFieldDeclarationSyntax field:
                Name(field);
                break;
            default:
                if (Written(node) is { } name)
                    Keep(node, name);
                break;
        }
    }

    private static string? Written(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        EventDeclarationSyntax declared => declared.Identifier.ValueText,
        DelegateDeclarationSyntax type => type.Identifier.ValueText,
        IndexerDeclarationSyntax => WrittenDeclaration.Indexer,
        DestructorDeclarationSyntax => WellKnownMemberNames.DestructorName,
        _ => null,
    };

    private void Name(BaseNamespaceDeclarationSyntax space)
    {
        foreach (var (index, segment) in SpaceName.Segments(space.Name).Index())
        {
            if (isWanted(segment))
                found.Add(new(space, segment, index));
        }
    }

    private void Name(BaseTypeDeclarationSyntax type)
    {
        Keep(type, type.Identifier.ValueText);

        if (type is not RecordDeclarationSyntax { ParameterList: { } parameters })
            return;

        foreach (var parameter in parameters.Parameters)
            Keep(parameter, parameter.Identifier.ValueText);
    }

    private void Name(BaseFieldDeclarationSyntax field)
    {
        foreach (var variable in field.Declaration.Variables)
            Keep(variable, variable.Identifier.ValueText);
    }

    private void Keep(SyntaxNode node, string name)
    {
        if (isWanted(name))
            found.Add(new(node, name));
    }
}
