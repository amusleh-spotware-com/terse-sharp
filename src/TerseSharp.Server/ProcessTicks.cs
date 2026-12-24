namespace TerseSharp.Server;

internal static class ProcessTicks
{
    private const int StartTimeAfterName = 19;

    public static async Task<long?> StartedAsync(int pid, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux())
            return null;

        try
        {
            return Parse(await File.ReadAllTextAsync(string.Create(CultureInfo.InvariantCulture, $"/proc/{pid}/stat"), cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static long? Parse(ReadOnlySpan<char> stat)
    {
        var fields = stat[(stat.LastIndexOf(')') + 1)..].Trim();
        var index = 0;

        foreach (var field in fields.Split(' '))
        {
            if (index++ == StartTimeAfterName)
                return long.TryParse(fields[field], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) ? ticks : null;
        }

        return null;
    }
}
