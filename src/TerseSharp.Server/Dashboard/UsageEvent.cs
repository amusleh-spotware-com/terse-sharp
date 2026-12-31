using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Server.Dashboard;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(CallEvent), "call")]
[JsonDerivedType(typeof(BlockEvent), "block")]
[JsonDerivedType(typeof(AgentEvent), "agent")]
internal closed record UsageEvent(DateTimeOffset At, string Repository, string Session);

internal sealed record CallEvent(DateTimeOffset At, string Repository, string Session, string Tool, string Outcome) : UsageEvent(At, Repository, Session)
{
    public required string Client { get; init; }

    public required string Version { get; init; }

    public required long Milliseconds { get; init; }

    public required int InputCharacters { get; init; }

    public required int OutputCharacters { get; init; }

    public long? BaselineCharacters { get; init; }

    public long? InputTokens { get; init; }

    public long? OutputTokens { get; init; }

    public long? BaselineTokens { get; init; }

    public int SurfaceTokens { get; init; }

    public long? RepeatedRunMilliseconds { get; init; }

    public int RoundTrips { get; init; }

    public ImmutableArray<RuleFinding> Findings { get; init; } = [];

    public string? CallId { get; init; }

    public ImmutableArray<SeenFile> Files { get; init; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Partial { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Preview { get; init; }

    public string? RefusedPart { get; init; }

    public string Arguments { get; init; } = string.Empty;

    public string Answer { get; init; } = string.Empty;
}

internal sealed record BlockEvent(DateTimeOffset At, string Repository, string Session, string Tool, string Replacement) : UsageEvent(At, Repository, Session)
{
    public string Text { get; init; } = string.Empty;
}

internal sealed record AgentEvent(DateTimeOffset At, string Repository, string Session) : UsageEvent(At, Repository, Session)
{
    public const string Shared = "agents";

    public string Agent { get; init; } = string.Empty;

    public ImmutableArray<string> Calls { get; init; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Forked { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Compacted { get; init; }
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(UsageEvent))]
internal sealed partial class UsageJson : JsonSerializerContext;
