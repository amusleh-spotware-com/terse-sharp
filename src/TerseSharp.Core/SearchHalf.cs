using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public static class SearchHalf
{
    public const string Source = "src";
    public const string Test = "test";

    public static TerseError? Refusal(string? scope, string? root) => (scope, root) switch
    {
        (null or "", _) => null,
        (not (Source or Test), _) => Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"scope='{scope}' is not a known half of the solution"),
            "pass scope=src, scope=test, or leave it empty to search both"),
        (_, { Length: > 0 }) => Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"scope= splits the loaded solution's projects, and '{root}' lies outside them"),
            "drop scope=, or narrow with glob= or exclude="),
        _ => null,
    };

    internal static HalfScope? Of(Solution solution, string? scope) => scope is { Length: > 0 }
        ? new(solution.Projects.Select(static project => project.FilePath), TestScope.TestProjectsOf(solution, allowDirect: false), scope is Test)
        : null;
}
