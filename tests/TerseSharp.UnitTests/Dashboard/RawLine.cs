using System.Text.Json;
using System.Text.Json.Nodes;

namespace TerseSharp.UnitTests.Dashboard;

internal sealed class RawLine(JsonObject json)
{
    private static readonly string[] FileTools = ["read_text", "get_symbol_source"];

    public DateTimeOffset At => json["at"]?.GetValue<DateTimeOffset>() ?? default;

    public string Reader => Text("session") + "/" + Text("agent");

    public string Unknown => "?" + Text("session");

    public bool IsRead => Says("kind", "call") && FileTools.Contains(Text("tool"), StringComparer.Ordinal);

    public IEnumerable<string> Calls => (json["calls"] as JsonArray ?? []).Select(static call => call?.GetValue<string>() ?? string.Empty);

    public KeyValuePair<string, long>[] Files =>
    [
        .. (json["files"] as JsonArray ?? []).OfType<JsonObject>().Select(static file => KeyValuePair.Create(file["key"]?.GetValue<string>() ?? string.Empty, file["tokens"]?.GetValue<long>() ?? 0)),
    ];

    public bool Has(string name) => json[name]?.GetValueKind() is JsonValueKind.True;

    public bool Says(string name, string value) => string.Equals(Text(name), value, StringComparison.Ordinal);

    public string Text(string name) => json[name]?.GetValueKind() is JsonValueKind.String ? json[name]?.GetValue<string>() ?? string.Empty : string.Empty;

    public long Returned(string file) => Entry(file)?["returnedTokens"]?.GetValue<long>() ?? 0;

    public bool IsClipped(string file) => Entry(file)?["clipped"]?.GetValueKind() is JsonValueKind.True;

    private JsonNode? Entry(string file) => (json["files"] as JsonArray ?? []).Single(entry => string.Equals(entry?["key"]?.GetValue<string>(), file, StringComparison.Ordinal));

    public override string ToString() => json.ToJsonString();

    public string Settled(bool known, long baseline, long roundTrips)
    {
        var settled = json.DeepClone().AsObject();
        var isMeasured = known && Files.Length > 0;

        settled.Remove("baselineTokens");
        settled.Remove("baselineCharacters");
        settled["roundTrips"] = isMeasured ? roundTrips : 0;
        settled["unattributed"] = !known && Files.Length > 0;

        if (isMeasured)
            settled["baselineTokens"] = baseline;

        return settled.ToJsonString();
    }
}
