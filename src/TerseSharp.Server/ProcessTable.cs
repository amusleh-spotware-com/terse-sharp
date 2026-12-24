namespace TerseSharp.Server;

internal readonly record struct ProcessRow(int Id, int Parent);

internal static class ProcessTable
{
    public static async Task<IReadOnlyList<ProcessRow>> ReadAsync()
    {
        if (OperatingSystem.IsWindows())
            return WindowsProcesses.Read();

        return OperatingSystem.IsLinux() ? await ProcAsync().ConfigureAwait(false) : [];
    }

    internal static int? ParentOf(ReadOnlySpan<char> stat)
    {
        var state = stat[(stat.LastIndexOf(')') + 1)..].TrimStart();

        if (state.Length < 3)
            return null;

        var parent = state[2..];
        var end = parent.IndexOf(' ');
        var digits = end < 0 ? parent : parent[..end];

        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
    }

    private static async Task<List<ProcessRow>> ProcAsync()
    {
        List<ProcessRow> rows = [with(512)];

        foreach (var directory in Directory.EnumerateDirectories("/proc"))
        {
            if (int.TryParse(Path.GetFileName(directory.AsSpan()), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                && await ParentAsync(directory).ConfigureAwait(false) is { } parent)
            {
                rows.Add(new ProcessRow(id, parent));
            }
        }

        return rows;
    }

    private static async Task<int?> ParentAsync(string directory)
    {
        try
        {
            return ParentOf(await File.ReadAllTextAsync(Path.Join(directory, "stat")).ConfigureAwait(false));
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
