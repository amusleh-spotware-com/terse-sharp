namespace TerseSharp.Server;

public readonly record struct WorkspaceAllowance(int Kept, int Spare);

public static class WorkspaceLimit
{
    public const int Default = 4;

    public const int Most = 16;

    private const long BytesPerSolution = 4L * 1024 * 1024 * 1024;

    public const string Variable = "TERSE_MAX_WORKSPACES";

    public static WorkspaceAllowance Allowed(int? option) =>
        Allowed(option, Environment.GetEnvironmentVariable(Variable), GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);

    public static WorkspaceAllowance Allowed(int? option, string? environment, long memoryBytes) =>
        new(Resolve(option, environment), Chosen(option, environment) is null ? OfMemory(memoryBytes) - Default : 0);

    public static int Resolve(int? option, string? environment) => Chosen(option, environment) ?? Default;

    private static int OfMemory(long bytes) => (int)Math.Clamp(bytes / BytesPerSolution, Default, Most);

    private static int? Chosen(int? option, string? environment) =>
        option is { } given ? Valid(given) : Valid(Parse(environment));

    private static int? Parse(string? environment) =>
        int.TryParse(environment, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;

    private static int? Valid(int? candidate) => candidate is > 0 ? candidate : null;
}
