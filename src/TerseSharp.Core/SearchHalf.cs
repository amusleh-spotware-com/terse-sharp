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

    internal static List<WorkspacePath> Kept(Solution solution, List<WorkspacePath> files, string? scope)
    {
        if (scope is not { Length: > 0 })
            return files;

        var tests = Directories(TestScope.TestProjectsOf(solution, allowDirect: false));
        var projects = Directories(solution.Projects.Select(static project => project.FilePath));

        return files.FindAll(file => Under(projects, file) && Under(tests, file) == scope is Test);
    }

    private static bool Under(string[] directories, WorkspacePath file) =>
        Array.Exists(directories, directory => PathBoundary.Contains(directory, file.FullPath));

    private static string[] Directories(IEnumerable<string?> projects) =>
        [.. projects.Select(Path.GetDirectoryName).OfType<string>().Distinct(StringComparer.FromComparison(PathBoundary.Comparison))];
}
