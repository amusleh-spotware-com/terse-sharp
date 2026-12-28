namespace TerseSharp.Core;

public readonly record struct LoadAxes(string? TargetFramework, string? Configuration = null)
{
    public bool Same(LoadAxes other) => Same(TargetFramework, other.TargetFramework) && Same(Configuration, other.Configuration);

    public LoadAxes Over(LoadAxes previous) => new(Given(TargetFramework) ?? previous.TargetFramework, Given(Configuration) ?? previous.Configuration);

    public Dictionary<string, string> Properties()
    {
        Dictionary<string, string> properties = [with(StringComparer.Ordinal)];

        if (Given(TargetFramework) is { } framework)
            properties["TargetFramework"] = framework;

        if (Given(Configuration) is { } configuration)
            properties["Configuration"] = configuration;

        return properties;
    }

    private static string? Given(string? value) => value is { Length: > 0 } ? value : null;

    private static bool Same(string? left, string? right) =>
        string.Equals(left ?? string.Empty, right ?? string.Empty, StringComparison.OrdinalIgnoreCase);
}
