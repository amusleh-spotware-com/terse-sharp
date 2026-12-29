using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class EfOperators
{
    private const string AsyncSuffix = "Async";

    private static readonly FrozenSet<string> Tests = FrozenSet.Create(
        StringComparer.Ordinal,
        "Where", "First", "FirstOrDefault", "Single", "SingleOrDefault", "Last", "LastOrDefault", "Any", "All", "Count", "LongCount");

    private static readonly FrozenSet<string> Sorts = FrozenSet.Create(StringComparer.Ordinal, "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending");

    public static bool IsTest(string name) => Tests.GetAlternateLookup<ReadOnlySpan<char>>().Contains(StemOf(name));

    public static bool IsSort(string name) => Sorts.Contains(name);

    public static bool Decides(string name) => IsTest(name) || IsSort(name);

    public static bool RunsInDatabase(InvocationExpressionSyntax call, RuleContext context) =>
        context.SymbolOf(call) is IMethodSymbol { ContainingType.Name: "Queryable" or "EntityFrameworkQueryableExtensions" };

    public static ReadOnlySpan<char> StemOf(string name) =>
        name.EndsWith(AsyncSuffix, StringComparison.Ordinal) ? name.AsSpan(0, name.Length - AsyncSuffix.Length) : name;
}
