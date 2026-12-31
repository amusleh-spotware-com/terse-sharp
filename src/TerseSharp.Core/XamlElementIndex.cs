using System.Collections.Concurrent;

namespace TerseSharp.Core;

internal readonly record struct XamlHit(int File, int Element);

internal enum XamlField
{
    Type,
    Name,
    Key,
    Uid,
    Binding,
}

internal sealed class XamlElementIndex(IReadOnlyList<XamlFileRecord> files)
{
    private readonly ConcurrentDictionary<XamlField, Dictionary<string, List<XamlHit>>> built = new();

    public static XamlField FieldOf(string kind) => kind.ToLowerInvariant() switch
    {
        "name" => XamlField.Name,
        "resource" or "key" => XamlField.Key,
        "uid" => XamlField.Uid,
        "binding" => XamlField.Binding,
        _ => XamlField.Type,
    };

    public IReadOnlyList<XamlHit> Of(XamlField field, string value) => field is XamlField.Binding
        ? [.. PathSweep.Parts(files.Count, file => Bound(file, value), CancellationToken.None).SelectMany(static found => found)]
        : built.GetOrAdd(field, Build).GetValueOrDefault(value, []);

    private List<XamlHit> Bound(int file, string value)
    {
        List<XamlHit> found = [];
        var elements = files[file].Elements;

        for (var element = 0; element < elements.Count; element++)
        {
            if (elements[element].Attributes.Any(attribute => attribute.Value.Contains(value, StringComparison.Ordinal)))
                found.Add(new(file, element));
        }

        return found;
    }

    private Dictionary<string, List<XamlHit>> Build(XamlField field)
    {
        Dictionary<string, List<XamlHit>> found = [with(StringComparer.Ordinal)];

        for (var file = 0; file < files.Count; file++)
        {
            var elements = files[file].Elements;

            for (var element = 0; element < elements.Count; element++)
            {
                if (Read(elements[element], field) is { } value)
                    (found.TryGetValue(value, out var hits) ? hits : found[value] = []).Add(new(file, element));
            }
        }

        return found;
    }

    private static string? Read(in XamlElementFact element, XamlField field) => field switch
    {
        XamlField.Name => element.Name,
        XamlField.Key => element.Key,
        XamlField.Uid => element.Uid,
        _ => element.TypeName,
    };
}
