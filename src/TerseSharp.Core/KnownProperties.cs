namespace TerseSharp.Core;

internal readonly record struct KnownProperties(WrittenProperty[] Known)
{
    private const int MaxDepth = 8;

    public static KnownProperties From(IEnumerable<WrittenProperty> written) => new(
    [
        .. written
            .GroupBy(static property => property.Name, StringComparer.OrdinalIgnoreCase)
            .Where(static group => group.Count() is 1 && group.First() is { IsFixed: true } property && !property.Value.Contains(Reference(property.Name), StringComparison.OrdinalIgnoreCase))
            .Select(static group => group.First()),
    ]);

    public string Expand(string text)
    {
        var expanded = text;

        for (var depth = 0; depth < MaxDepth && expanded.Contains("$(", StringComparison.Ordinal); depth++)
        {
            var next = Known.Aggregate(expanded, static (current, property) => current.Replace(Reference(property.Name), property.Value, StringComparison.OrdinalIgnoreCase));

            if (string.Equals(next, expanded, StringComparison.Ordinal))
                break;

            expanded = next;
        }

        return expanded;
    }

    private static string Reference(string name) => "$(" + name + ")";
}
