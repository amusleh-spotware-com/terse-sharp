using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace TerseSharp.Server.Dashboard;

internal readonly record struct SeenFile(string Key, long Characters, long Tokens)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long ReturnedCharacters { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long ReturnedTokens { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Clipped { get; init; }

    [JsonIgnore]
    public TextSize Size => new(Characters, Tokens);

    [JsonIgnore]
    public TextSize Returned => new(ReturnedCharacters, ReturnedTokens);
}

internal sealed record FileReads(ImmutableArray<SeenFile> Files, bool Partial)
{
    public static FileReads None { get; } = new([], Partial: false);
}
