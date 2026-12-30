using System.Reflection.Metadata;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

internal sealed class ReferencedNames(string name)
{
    private readonly string simple = Simple(name);
    private readonly Dictionary<string, bool> known = [with(PathBoundary.Comparer)];

    public bool MayBeIn(Project project) => project.MetadataReferences.Any(MayDeclare);

    private static string Simple(ReadOnlySpan<char> name) => name[(name.LastIndexOfAny('.', '+') + 1)..].ToString();

    private bool MayDeclare(MetadataReference reference)
    {
        if (reference is not PortableExecutableReference { FilePath: { Length: > 0 } path } file)
            return true;

        if (known.TryGetValue(path, out var declares))
            return declares;

        return known[path] = Declares(file);
    }

    private bool Declares(PortableExecutableReference reference)
    {
        try
        {
            return reference.GetMetadata() is not AssemblyMetadata assembly || assembly.GetModules().Any(module => Declares(module.GetMetadataReader()));
        }
        catch (Exception exception) when (exception is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    private bool Declares(MetadataReader reader)
    {
        foreach (var handle in reader.TypeDefinitions)
        {
            var declared = reader.GetTypeDefinition(handle).Name;

            if (reader.StringComparer.StartsWith(declared, simple))
                return true;
        }

        return false;
    }
}
