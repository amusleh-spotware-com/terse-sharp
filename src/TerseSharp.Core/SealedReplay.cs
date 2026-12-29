using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

public static class SealedReplay
{
    private const string Modifier = "sealed ";

    public static string[]? From(TerseError error, IReadOnlyList<string>? payloads)
    {
        if (payloads is null || error.Violations.IsEmpty || !error.Violations.All(static finding => finding is { Rule: PolicyRule.SealedByDefault, Code: null }))
            return null;

        string[] wanted = [.. error.Violations.Select(static finding => finding.Declaration).Distinct(StringComparer.Ordinal)];
        OpenType[][] found = [.. payloads.Select(text => Found(text, wanted))];

        return Array.TrueForAll(wanted, name => found.Sum(types => types.Count(type => IsCalled(name, type.Name))) is 1)
            ? [.. payloads.Zip(found, Sealed)]
            : null;
    }

    private static OpenType[] Found(string text, string[] wanted) =>
    [
        .. CSharpSyntaxTree.ParseText(text)
            .GetRoot()
            .DescendantNodes()
            .OfType<TypeDeclarationSyntax>()
            .Where(static type => type is ClassDeclarationSyntax or RecordDeclarationSyntax)
            .Select(static type => new OpenType(DeclarationName.Of(type), Place(type)))
            .Where(type => Array.Exists(wanted, name => IsCalled(name, type.Name))),
    ];

    private static bool IsCalled(string wanted, string name) =>
        string.Equals(wanted, name, StringComparison.Ordinal) || wanted.EndsWith("." + name, StringComparison.Ordinal);

    private static int Place(TypeDeclarationSyntax type) => type.Modifiers.IndexOf(SyntaxKind.PartialKeyword) is >= 0 and var index
        ? type.Modifiers[index].SpanStart
        : type.Keyword.SpanStart;

    private static string Sealed(string text, OpenType[] types) =>
        types.OrderByDescending(static type => type.At).Aggregate(text, static (written, type) => written.Insert(type.At, Modifier));

    private readonly record struct OpenType(string Name, int At);
}
