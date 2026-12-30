using System.Collections.Specialized;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

internal sealed record ApiRequest(string Method, string Path, NameValueCollection Query, ReadOnlyMemory<byte> Body)
{
    private const int DefaultDays = 7;
    private const int DefaultPage = 50;
    private const int MaxPage = 200;

    public UsageQuery Usage(TimeProvider clock) => new(
        Number("days", DefaultDays, DashboardSettings.MaxDays),
        Text("repo"),
        Text("session"),
        clock.GetUtcNow(),
        clock.LocalTimeZone);

    public CallFilter Filter() => new(
        Text("tool") ?? string.Empty,
        Text("outcome") ?? string.Empty,
        Text("text") ?? string.Empty,
        Number("skip", 0, int.MaxValue),
        Number("take", DefaultPage, MaxPage));

    public string? Text(string name) => Query[name] is { Length: > 0 } text ? text : null;

    public long Whole(string name) => long.TryParse(Query[name], NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : -1;

    public T? Read<T>(JsonTypeInfo<T> type) where T : class
    {
        try
        {
            return JsonSerializer.Deserialize(Body.Span, type);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private int Number(string name, int fallback, int most) =>
        int.TryParse(Query[name], NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? Math.Min(value, most) : fallback;
}

internal sealed record ApiAnswer(int Status, byte[] Body)
{
    public static ApiAnswer Success<T>(T value, JsonTypeInfo<T> type) => new(200, JsonSerializer.SerializeToUtf8Bytes(value, type));

    public static ApiAnswer Fault(int status, string message) => new(status, JsonSerializer.SerializeToUtf8Bytes(new ApiFault(message), DashboardJson.Default.ApiFault));
}
