using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

public static partial class PolicyService
{
    private const int MinimumLiteralLength = 5;
    private const int ShownLiteralLength = 60;

    private static Measure? Fields(BaseTypeDeclarationSyntax type, Scope scope) =>
        type is TypeDeclarationSyntax declaration
            ? Over(InstanceFields(declaration), scope.Limit(PolicyRule.FieldsPerType), "fields")
            : null;

    private static int InstanceFields(TypeDeclarationSyntax declaration)
    {
        var count = 0;

        foreach (var member in declaration.Members)
        {
            if (member is FieldDeclarationSyntax field && CountsAsField(field.Modifiers))
                count += field.Declaration.Variables.Count;
        }

        return count;
    }

    private static bool CountsAsField(SyntaxTokenList modifiers) =>
        !modifiers.Any(SyntaxKind.ConstKeyword)
        && !(modifiers.Any(SyntaxKind.StaticKeyword) && modifiers.Any(SyntaxKind.ReadOnlyKeyword));

    private static Measure? Locals(MemberDeclarationSyntax member, Scope scope)
    {
        if ((member is MethodDeclarationSyntax method && IsTest(method)) || Body(member) is not { } body)
            return null;

        var count = body.DescendantNodes(static node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
            .Count(IsLocal);

        return Over(count, scope.Limit(PolicyRule.LocalsPerMethod), "locals");
    }

    private static bool IsLocal(SyntaxNode node) =>
        node is VariableDeclaratorSyntax or SingleVariableDesignationSyntax or ForEachStatementSyntax
            or CatchDeclarationSyntax { Identifier.RawKind: not 0 };

    private static void Literals(SyntaxNode root, Scope scope)
    {
        if (!scope.Options.Enforces(PolicyRule.DuplicatedLiterals))
            return;

        foreach (var type in root.DescendantNodes(static node => node is not TypeDeclarationSyntax).OfType<TypeDeclarationSyntax>())
            Repeats(type, scope);
    }

    private static void Repeats(TypeDeclarationSyntax type, Scope scope)
    {
        var limit = scope.Limit(PolicyRule.DuplicatedLiterals);

        foreach (var (text, count) in Occurrences(type))
            scope.Check(PolicyRule.DuplicatedLiterals, type, Repeated(text, count, limit));
    }

    private static Dictionary<string, int> Occurrences(TypeDeclarationSyntax type)
    {
        Dictionary<string, int> counts = [];

        foreach (var literal in type.DescendantNodes(static node => node is not AttributeListSyntax).OfType<LiteralExpressionSyntax>())
        {
            if (Countable(literal.Token))
                CollectionsMarshal.GetValueRefOrAddDefault(counts, literal.Token.ValueText, out _)++;
        }

        return counts;
    }

    private static bool Countable(SyntaxToken token) =>
        token.IsKind(SyntaxKind.StringLiteralToken)
        && token.ValueText.Length >= MinimumLiteralLength
        && token.ValueText.AsSpan().IndexOfAny('\r', '\n') < 0;

    private static Measure? Repeated(string text, int count, int limit) =>
        count < limit
            ? null
            : new Measure(
                string.Create(CultureInfo.InvariantCulture, $"\"{(text.Length <= ShownLiteralLength ? text : string.Concat(text.AsSpan(0, ShownLiteralLength - 3), "..."))}\" {count} times"),
                limit.ToString(CultureInfo.InvariantCulture),
                "reaches");
}
