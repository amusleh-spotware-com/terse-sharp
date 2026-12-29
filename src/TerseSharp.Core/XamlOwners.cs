using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class XamlOwners
{
    private const string Undecided = "unknown";

    public static Project[] Find(Solution solution, string path)
    {
        Project[] holders = [.. solution.Projects.Where(project => DirectoryOf(project) is { Length: > 0 } directory && PathBoundary.Contains(directory, path))];
        var nearest = holders.Select(static project => DirectoryOf(project).Length).DefaultIfEmpty().Max();

        return [.. holders.Where(project => DirectoryOf(project).Length == nearest)];
    }

    public static string DialectOf(string declared, IReadOnlyList<Project> owners)
    {
        if (declared is not XamlPage.Wpf)
            return declared;

        return (References(owners, IsWindowsUi), References(owners, IsPresentation)) switch
        {
            (true, true) => Undecided,
            (true, false) => XamlPage.WinUi,
            _ => declared,
        };
    }

    private static bool References(IReadOnlyList<Project> owners, Func<string?, bool> isWanted) =>
        owners.SelectMany(static owner => owner.MetadataReferences).Any(reference => isWanted(Path.GetFileNameWithoutExtension(reference.Display)));

    private static bool IsPresentation(string? assembly) => assembly is "PresentationFramework";

    private static bool IsWindowsUi(string? assembly) => assembly is "Microsoft.WinUI" or "Uno.UI" or "Windows" or "Windows.Foundation.UniversalApiContract";

    private static string DirectoryOf(Project project) => Path.GetDirectoryName(project.FilePath) ?? string.Empty;
}
