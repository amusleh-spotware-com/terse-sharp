using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class InheritedAttributes
{
    private const string Suffix = "Attribute";

    public static string Repeated(INamedTypeSymbol parent)
    {
        string[] names = [.. parent.GetAttributes().Select(static attribute => attribute.AttributeClass).OfType<INamedTypeSymbol>().Where(IsInherited).Select(static type => Short(type.Name)).Distinct(StringComparer.Ordinal)];

        return names.Length is 0 ? "" : "; repeat its attributes " + string.Join(", ", names);
    }

    private static bool IsInherited(INamedTypeSymbol attribute) => !attribute.GetAttributes().Any(static usage =>
        usage.AttributeClass is { Name: "AttributeUsageAttribute" }
        && usage.NamedArguments.Any(static argument => argument is { Key: "Inherited", Value.Value: false }));

    private static string Short(string name) => name.EndsWith(Suffix, StringComparison.Ordinal) ? name[..^Suffix.Length] : name;
}
