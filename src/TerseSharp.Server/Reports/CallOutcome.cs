namespace TerseSharp.Server.Reports;

internal static class CallOutcome
{
    public const string Succeeded = "ok";
    public const string UnknownError = "Other";
    public const string UnknownTool = "unknown";

    private const string Marker = "ERROR ";

    public static string Tool(string? name) => name is null ? UnknownTool : ToolGroups.Named(name) ?? UnknownTool;

    public static string Parse(ReadOnlySpan<char> answer)
    {
        var text = answer.TrimStart();

        if (!text.StartsWith(Marker, StringComparison.Ordinal))
            return Succeeded;

        var rest = text[Marker.Length..];
        var end = rest.IndexOf(':');

        return end > 0 && Enum.TryParse<TerseErrorCode>(rest[..end], out var code) && Enum.IsDefined(code)
            ? code.ToString()
            : UnknownError;
    }
}
