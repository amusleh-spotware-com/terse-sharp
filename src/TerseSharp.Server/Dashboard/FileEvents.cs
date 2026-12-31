using System.Collections.Immutable;
using System.Text.Json;

namespace TerseSharp.Server.Dashboard;

internal sealed record FileEvents(long Read, ImmutableArray<IndexedCall> Calls, ImmutableArray<BlockEvent> Blocks, int Unreadable)
{
    public static FileEvents None { get; } = new(0, [], [], 0);

    public ImmutableArray<AgentEvent> Agents { get; init; } = [];

    public FileEvents Extended(string path, byte[] bytes, Func<long> nextId)
    {
        var calls = Calls.ToBuilder();
        var blocks = Blocks.ToBuilder();
        var agents = Agents.ToBuilder();
        var unreadable = Unreadable;

        foreach (var range in bytes.AsSpan().Split((byte)'\n'))
        {
            var (offset, length) = range.GetOffsetAndLength(bytes.Length);

            switch (Parsed(bytes.AsSpan(offset, length)))
            {
                case CallEvent call:
                    calls.Add(new(nextId(), call with { Arguments = string.Empty, Answer = string.Empty }, new(path, Read + offset, length)));
                    break;
                case BlockEvent block:
                    blocks.Add(block);
                    break;
                case AgentEvent agent:
                    agents.Add(agent);
                    break;
                default:
                    unreadable += length > 0 ? 1 : 0;
                    break;
            }
        }

        return new(Read + bytes.Length, calls.ToImmutable(), blocks.ToImmutable(), unreadable) { Agents = agents.ToImmutable() };
    }

    public static UsageEvent? Parsed(ReadOnlySpan<byte> line)
    {
        try
        {
            return line.IsEmpty ? null : JsonSerializer.Deserialize(line, UsageJson.Default.UsageEvent);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return null;
        }
    }
}
