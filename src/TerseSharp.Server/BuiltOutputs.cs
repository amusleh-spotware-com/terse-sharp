using System.Collections.Concurrent;

namespace TerseSharp.Server;

internal static class BuiltOutputs
{
    private static readonly ConcurrentDictionary<string, string> Latest = new(StringComparer.OrdinalIgnoreCase);

    public static void Remember(IEnumerable<string> outputs)
    {
        foreach (var output in outputs)
            Latest[Path.GetFileName(output)] = output;
    }

    public static string Fresher(StaleBinary binary, string root) =>
        Latest.TryGetValue(Path.GetFileName(binary.OutputPath), out var output)
        && !PathBoundary.Comparer.Equals(output, binary.OutputPath)
        && File.Exists(output)
            ? string.Create(CultureInfo.InvariantCulture, $", while the last build wrote {PositionFormat.Relative(root, output)} - pass the configuration= and properties= that build used")
            : string.Empty;
}
