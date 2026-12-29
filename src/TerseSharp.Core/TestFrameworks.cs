using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal static class TestFrameworks
{
    private static readonly string[] Names = ["xunit", "nunit", "mstest", "Microsoft.TestPlatform", "Microsoft.VisualStudio.TestPlatform"];

    public static bool AreReferencedBy(Project project) => project.MetadataReferences
        .Select(static reference => reference.Display)
        .OfType<string>()
        .Select(Path.GetFileNameWithoutExtension)
        .OfType<string>()
        .Any(IsNamed);

    public static bool IsPackage(string package) =>
        (IsNamed(package) || package.Equals("Microsoft.NET.Test.Sdk", StringComparison.OrdinalIgnoreCase))
        && !package.EndsWith(".Analyzers", StringComparison.OrdinalIgnoreCase);

    private static bool IsNamed(string name) =>
        Array.Exists(Names, framework => name.Contains(framework, StringComparison.OrdinalIgnoreCase));
}
