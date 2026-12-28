namespace TerseSharp.Server.Reports;

internal sealed record ReportFolder(string Root)
{
    private const string DraftPattern = "*.md";
    private const string NamesFile = "private-names.txt";
    private const string DraftFolder = "drafts";

    public string Summary => Path.Join(Root, "summary.md");

    public string Evidence => Path.Join(Root, "evidence.md");

    public string Names => Path.Join(Root, NamesFile);

    public string Drafts => Path.Join(Root, DraftFolder);

    public static string All(string home) => Path.Join(home, ".terse", "reports");

    public static ReportFolder Create(string home, DateTimeOffset now) =>
        new(Path.Join(All(home), now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)));

    public static string[] DraftsAt(string home, string? target) => target switch
    {
        { Length: > 0 } when File.Exists(target) => [Path.GetFullPath(target)],
        { Length: > 0 } when Directory.Exists(Path.Join(target, DraftFolder)) => Listed(Path.Join(target, DraftFolder)),
        { Length: > 0 } => Listed(target),
        _ => Newest(home),
    };

    public static async Task<string[]> PrivateNamesAsync(string draft, CancellationToken cancellationToken)
    {
        var names = Path.GetFullPath(Path.Join(Path.GetDirectoryName(draft), "..", NamesFile));

        return
        [
            Environment.UserName,
            Environment.MachineName,
            .. File.Exists(names) ? await File.ReadAllLinesAsync(names, cancellationToken).ConfigureAwait(false) : [],
        ];
    }

    private static string[] Newest(string home) => !Directory.Exists(All(home))
        ? []
        : Directory.GetDirectories(All(home))
            .OrderDescending(StringComparer.Ordinal)
            .Select(folder => Listed(new ReportFolder(folder).Drafts))
            .FirstOrDefault(drafts => drafts.Length > 0) ?? [];

    private static string[] Listed(string folder) => Directory.Exists(folder)
        ? [.. Directory.GetFiles(folder, DraftPattern).Order(StringComparer.Ordinal)]
        : [];
}
