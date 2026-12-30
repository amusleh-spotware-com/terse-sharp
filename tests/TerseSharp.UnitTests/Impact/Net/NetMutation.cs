using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.UnitTests.Impact.Net;

internal static class NetMutation
{
    private static readonly SyntaxKind[] Accesses = [SyntaxKind.PublicKeyword, SyntaxKind.InternalKeyword, SyntaxKind.PrivateKeyword, SyntaxKind.ProtectedKeyword];
    private static readonly SyntaxKind[] Traits = [SyntaxKind.AbstractKeyword, SyntaxKind.VirtualKeyword, SyntaxKind.StaticKeyword, SyntaxKind.SealedKeyword, SyntaxKind.NewKeyword];

    private static readonly string[] Added =
    [
        "private int Zed() => 1;\n", "public int Zed() => 1;\n", "private int zed;\n", "internal const int Zed = 3;\n", "private sealed class Zed { }\n", "public string ToString(int x) => \"\";\n",
        "public void Dispose() { }\n", "public class Lib { }\n", "public int N => 2;\n", "protected internal virtual void Hook() { }\n", "public static implicit operator string(int x) => \"\";\n", "public event System.Action? Rang;\n",
    ];

    private static readonly string[] Spaces = ["Lib", "Lib.V1", "Lib.V2", "Lib.Spots", "App", "Mid", "Other", "Friend", "Multi", "App.Lib"];
    private static readonly string[] Types = ["Order", "Globe", "Shape", "Person", "Worker", "IPort", "Tok", "Spot", "Parent", "Mold", "Seq", "Obsolete", "MarkAttribute", "Codes", "Inner", "Lib", "Api"];
    private static readonly string[] Kinds = ["public class {0} {{ }}", "public abstract class {0} {{ public abstract void Rise(); }}", "public interface {0} {{ void Rise(); }}", "public struct {0} {{ public int X; }}", "public static class {0} {{ public static int Twice(this int n) => n; }}", "internal class {0} {{ public int Old; }}", "public enum {0} {{ One }}", "public class {0} : System.Attribute {{ }}"];

    public static string Arrived(Random random) =>
        "namespace " + Spaces[random.Next(Spaces.Length)] + ";\n" + string.Format(System.Globalization.CultureInfo.InvariantCulture, Kinds[random.Next(Kinds.Length)], Types[random.Next(Types.Length)]) + "\n";

    public static string? Of(string text, CSharpParseOptions options, Random random)
    {
        var tree = CSharpSyntaxTree.ParseText(text, options).GetRoot();
        var members = tree.DescendantNodes().OfType<MemberDeclarationSyntax>().Where(static member => member is not BaseNamespaceDeclarationSyntax and not GlobalStatementSyntax).ToArray();
        var edited = members is [] ? null : Edited(tree, members[random.Next(members.Length)], random)?.ToFullString();

        return string.Equals(edited, text, StringComparison.Ordinal) ? null : edited;
    }

    private static SyntaxNode? Edited(SyntaxNode tree, MemberDeclarationSyntax member, Random random) => (random.Next(16), member) switch
    {
        (11, TypeDeclarationSyntax type) => Based(tree, type, random),
        (12, _) => Imported(tree, random),
        (13, TypeDeclarationSyntax type) => tree.ReplaceNode(type, Parsed(type.ToFullString().Replace(" class ", random.Next(2) is 0 ? " struct " : " interface ", StringComparison.Ordinal))),
        (14, _) when tree.DescendantNodes().OfType<IdentifierNameSyntax>().ToArray() is { Length: > 0 } names => tree.ReplaceNode(names[random.Next(names.Length)], SyntaxFactory.IdentifierName(Types[random.Next(Types.Length)]).WithTrailingTrivia(SyntaxFactory.Space)),
        (15, MemberDeclarationSyntax { Parent: BaseNamespaceDeclarationSyntax { Name: var space } }) => tree.ReplaceNode(space, SyntaxFactory.ParseName(Spaces[random.Next(Spaces.Length)]).WithTriviaFrom(space)),
        (0, _) => Stated(tree, member, random, static (root, statement) => root.RemoveNode(statement, SyntaxRemoveOptions.KeepExteriorTrivia)),
        (1, _) => Stated(tree, member, random, static (root, statement) => root.InsertNodesAfter(statement, [statement])),
        (2, _) => Swapped(tree, member, random),
        (3, _) => tree.RemoveNode(member, SyntaxRemoveOptions.KeepExteriorTrivia | SyntaxRemoveOptions.KeepUnbalancedDirectives),
        (4, _) => Reaccessed(tree, member, random),
        (5, MethodDeclarationSyntax method) => tree.ReplaceNode(method.ParameterList, method.ParameterList.AddParameters(SyntaxFactory.Parameter(SyntaxFactory.Identifier(" extra")).WithType(SyntaxFactory.ParseTypeName("int")))),
        (6, MethodDeclarationSyntax method) => tree.ReplaceToken(method.Identifier, Renamed(method.Identifier)),
        (6, BaseTypeDeclarationSyntax type) => tree.ReplaceToken(type.Identifier, Renamed(type.Identifier)),
        (6, PropertyDeclarationSyntax property) => tree.ReplaceToken(property.Identifier, Renamed(property.Identifier)),
        (7, MethodDeclarationSyntax method) => tree.ReplaceNode(method.ReturnType, SyntaxFactory.ParseTypeName("long").WithTriviaFrom(method.ReturnType)),
        (8 or 9, { Parent: TypeDeclarationSyntax }) => tree.InsertNodesAfter(member, [Parsed(Added[random.Next(Added.Length)])]),
        (10, _) => Traited(tree, member, random),
        _ => null,
    };

    private static SyntaxNode Based(SyntaxNode tree, TypeDeclarationSyntax type, Random random)
    {
        if (type.BaseList is { } held)
            return tree.RemoveNode(held, SyntaxRemoveOptions.KeepExteriorTrivia) ?? tree;

        var name = " : " + Spaces[random.Next(Spaces.Length)] + "." + Types[random.Next(Types.Length)] + " ";

        return tree.ReplaceNode(type, Parsed(type.WithIdentifier(type.Identifier.WithTrailingTrivia(SyntaxFactory.ParseTrailingTrivia("/**/"))).ToFullString().Replace("/**/", name, StringComparison.Ordinal)));
    }

    private static CompilationUnitSyntax? Imported(SyntaxNode tree, Random random)
    {
        var unit = (CompilationUnitSyntax)tree;
        var directive = SyntaxFactory.UsingDirective(SyntaxFactory.ParseName(" " + Spaces[random.Next(Spaces.Length)])).WithTrailingTrivia(SyntaxFactory.LineFeed);

        return unit.Usings is [var first, ..]
            ? unit.WithUsings(random.Next(3) switch { 0 => unit.Usings.Remove(first), 1 => unit.Usings.Replace(first, directive), _ => unit.Usings.Add(directive) })
            : unit.WithUsings([directive]);
    }

    private static SyntaxToken Renamed(SyntaxToken name) => SyntaxFactory.Identifier(name.ValueText + "Renamed").WithTriviaFrom(name);

    private static MemberDeclarationSyntax Parsed(string text) =>
        SyntaxFactory.ParseMemberDeclaration(text) ?? throw new InvalidOperationException(text);

    private static SyntaxNode? Stated(SyntaxNode tree, MemberDeclarationSyntax member, Random random, Func<SyntaxNode, StatementSyntax, SyntaxNode?> edit)
    {
        var statements = member.DescendantNodes().OfType<StatementSyntax>().Where(static statement => statement is { Parent: BlockSyntax } and not BlockSyntax).ToArray();

        return statements is [] ? null : edit(tree, statements[random.Next(statements.Length)]);
    }

    private static SyntaxNode? Swapped(SyntaxNode tree, MemberDeclarationSyntax member, Random random)
    {
        var names = member.DescendantNodes().OfType<IdentifierNameSyntax>().ToArray();
        var target = names is [] ? null : names[random.Next(names.Length)];

        return target is null ? null : tree.ReplaceNode(target, names[random.Next(names.Length)].WithTriviaFrom(target));
    }

    private static SyntaxNode? Reaccessed(SyntaxNode tree, MemberDeclarationSyntax member, Random random)
    {
        var access = member.Modifiers.FirstOrDefault(static modifier => Accesses.Contains(modifier.Kind()));

        return access == default ? null : tree.ReplaceToken(access, SyntaxFactory.Token(Accesses[random.Next(Accesses.Length)]).WithTriviaFrom(access));
    }

    private static SyntaxNode? Traited(SyntaxNode tree, MemberDeclarationSyntax member, Random random)
    {
        var trait = Traits[random.Next(Traits.Length)];
        var held = member.Modifiers.FirstOrDefault(modifier => modifier.IsKind(trait));

        return held == default
            ? tree.ReplaceNode(member, member.WithModifiers(member.Modifiers.Add(SyntaxFactory.Token(trait).WithTrailingTrivia(SyntaxFactory.Space))))
            : tree.ReplaceNode(member, member.WithModifiers(member.Modifiers.Remove(held)));
    }
}
