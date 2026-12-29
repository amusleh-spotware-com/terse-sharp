using System.Buffers;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TestLibraries
{
    public const string NUnit = "NUnit.Framework";

    private const string MSTest = "Microsoft.VisualStudio.TestTools.UnitTesting";

    private static readonly SearchValues<string> AttributeWords = SearchValues.Create(["Fact", "Theory", "Test"], StringComparison.Ordinal);

    private static readonly ImmutableArray<string> Marks =
    [
        "Xunit.FactAttribute",
        NUnit + ".TestAttribute",
        NUnit + ".TestCaseAttribute",
        NUnit + ".TestCaseSourceAttribute",
        MSTest + ".TestMethodAttribute",
    ];

    private static readonly ImmutableArray<string> Fluent = ["FluentAssertions", "AwesomeAssertions", "Shouldly"];

    private static readonly ImmutableArray<string> Frameworks = ["Xunit", NUnit, MSTest];

    public static bool LooksLikeTest(MethodDeclarationSyntax method) =>
        method.AttributeLists.SelectMany(static list => list.Attributes).Any(static attribute => attribute.Name.ToString().AsSpan().ContainsAny(AttributeWords));

    public static string? MarkOf(IMethodSymbol method) =>
        method.GetAttributes().Select(static attribute => MarkOf(attribute.AttributeClass)).FirstOrDefault(static mark => mark is not null);

    public static string CheckOf(string mark, string value) => mark switch
    {
        _ when mark.StartsWith(NUnit, StringComparison.Ordinal) => "Assert.That(" + value + ", Is.EqualTo(expected))",
        _ when mark.StartsWith(MSTest, StringComparison.Ordinal) => "Assert.AreEqual(expected, " + value + ")",
        _ => "Assert.Equal(expected, " + value + ")",
    };

    public static bool IsFluent(ISymbol? symbol) => Fluent.Any(root => LibraryNames.IsIn(symbol, root));

    public static bool IsAssertion(ISymbol? symbol) =>
        IsFluent(symbol) || (symbol?.ContainingType is { Name: "Assert" or "Record" or "StringAssert" or "CollectionAssert" } && Frameworks.Any(root => LibraryNames.IsIn(symbol, root)));

    private static string? MarkOf(INamedTypeSymbol? attribute) =>
        Marks.FirstOrDefault(mark => RuleGuards.IsOrDerivesFrom(attribute, mark));
}
