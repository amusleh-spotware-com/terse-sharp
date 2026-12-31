using TerseSharp.Server.Dashboard;

namespace TerseSharp.UnitTests.Dashboard;

public sealed class AgentLedgerTests
{
    private const string Main = "";
    private const string Helper = "helper";
    private const string Fork = "fork";
    private const string Unknown = "?";

    private static readonly DateTimeOffset Start = new(2026, 12, 31, 10, 0, 0, TimeSpan.Zero);
    private static readonly SeenFile Small = new("small", 4_000, 1_000);
    private static readonly SeenFile Other = new("other", 2_000, 500);
    private static readonly SeenFile Long = new("long", 160_000, 40_000);

    [Fact]
    public void EachAgent_HasItsOwnCredit()
    {
        var calls = Settled(Whole(Main, Small), Whole(Helper, Small), Whole(Main, Small), Whole(Helper, Small));

        Assert.Equal([1_000, 1_000, 0, 0], Baselines(calls));
        Assert.Equal([0, 0, -1, -1], calls.Select(static entry => entry.Call.RoundTrips));
    }

    [Fact]
    public void Batch_AvoidsARoundTripForEachNewFileButOne()
    {
        var calls = Settled(Whole(Main, Small), Whole(Main, Small, Other), Whole(Helper, Small, Other, Long));

        Assert.Equal([1_000, 500, 26_500], Baselines(calls));
        Assert.Equal([0, 0, 2], calls.Select(static entry => entry.Call.RoundTrips));
    }

    [Fact]
    public void PartialRead_CountsAsWhatItReturned_UntilTheFileIsUsedUp()
    {
        var calls = Settled(Part(Main, 400, Small), Part(Main, 400, Small), Whole(Main, Small), Part(Main, 400, Small));

        Assert.Equal([400, 400, 200, 0], Baselines(calls));
        Assert.Equal([0, 0, 0, -1], calls.Select(static entry => entry.Call.RoundTrips));
    }

    [Fact]
    public void PartialReadOfSeveralFiles_ChargesEachForItsOwnPart_AndAvoidsARoundTripForEachButOne()
    {
        var calls = Settled(Part(Main, 100, Small, Other, Long), Whole(Main, Other));

        Assert.Equal([300, 400], Baselines(calls));
        Assert.Equal([2, 0], calls.Select(static entry => entry.Call.RoundTrips));
    }

    [Fact]
    public void AgentWhoseOlderCallsWereDeleted_IsNotMeasured_UntilItReadsTheFileAgainOrIsCompacted()
    {
        CallEvent[] calls = [.. ((CallEvent[])[Whole(Main, Small), Whole(Main, Small), Whole(Helper, Small), Whole(Main, Other)]).Select(Timed)];
        var deleted = Agent(Main) with { Calls = ["gone"], At = Start.AddMinutes(-1) };
        var compacted = Agent(Main) with { Compacted = true, At = Start.AddMinutes(2.5) };

        Assert.Equal([null, 0, 1_000, 500], Baselines(Settled(calls, [deleted, compacted])));
        Assert.Equal([null, 0, 1_000, null], Baselines(Settled(calls, [deleted])));
        Assert.Equal([1_000, 0, 1_000, 500], Baselines(Settled(calls, [deleted with { At = Start.AddMinutes(1) }])));
        Assert.Equal([null, 0, 1_000, null], Baselines(Settled(calls, [deleted with { At = Start.AddMinutes(1) }], Start.AddMinutes(1.5))));
    }

    [Fact]
    public void FileClippedInTheMiddleOfABatch_CountsAsWhatItReturned_BesideWholeOnes()
    {
        var clipped = Long with { Clipped = true, ReturnedTokens = 2_000, ReturnedCharacters = 8_000 };
        var calls = Settled(Whole(Main, clipped, Small), Part(Main, 3_000, Long), Whole(Unknown, Other), Whole(Helper, clipped, Other), Whole(Helper, Other));

        Assert.Equal([3_000, 3_000, null, null, 0], Baselines(calls));
        Assert.Equal([1, -1, 0, 0, -1], calls.Select(static entry => entry.Call.RoundTrips));
    }

    [Fact]
    public void DeletionWithinTheHourOfTheOldestStoredCall_IsStillNoticed()
    {
        CallEvent[] calls = [Timed(Whole(Main, Small), 5)];
        var deleted = Agent(Main) with { Calls = ["gone"], At = Start.AddMinutes(9) };

        Assert.Equal([1_000], Baselines(Settled(calls, [deleted])));
        Assert.Equal([null], Baselines(Settled(calls, [deleted, Agent(Helper) with { Calls = ["older"], At = Start.AddMinutes(-1) }])));
    }

    [Fact]
    public void LongFile_IsOnePageForAWholeRead_AndAllOfItForAReaderThatPagesThroughIt()
    {
        var paged = Settled(Clipped(Main, 10_000, Long), Clipped(Main, 10_000, Long) with { Partial = true }, Clipped(Main, 10_000, Long) with { Partial = true }, Part(Main, 10_000, Long), Part(Main, 10_000, Long));

        Assert.Equal([25_000, 0], Baselines(Settled(Whole(Main, Long), Whole(Main, Long))));
        Assert.Equal([10_000, 10_000, 10_000, 10_000, 0], Baselines(paged));
        Assert.Equal(-2, paged.Take(4).Sum(static entry => entry.Call.RoundTrips));
    }

    [Fact]
    public void UnknownAgent_IsNotMeasured_AndLeavesADoubtOnlyForThoseWhoHaveNotReadTheFile()
    {
        var calls = Settled(Whole(Main, Small), Whole(Unknown, Small, Other), Whole(Main, Small), Part(Helper, 400, Other), Whole(Helper, Other), Whole(Helper, Other), Whole(Helper, Long));

        Assert.Equal([1_000, null, 0, null, null, 0, 25_000], Baselines(calls));
        Assert.Equal([false, true, false, true, true, false, false], calls.Select(static entry => entry.Unattributed));
        Assert.Equal(0, calls[1].Call.RoundTrips);
    }

    [Fact]
    public void Fork_IsMeasuredOnlyForFilesNobodyInItsConversationHasRead()
    {
        var calls = Settled(Whole(Main, Small), Whole(Fork, Small), Whole(Fork, Small), Whole(Fork, Other));

        Assert.Equal([1_000, null, 0, 500], Baselines(calls));
    }

    [Fact]
    public void Compaction_ReturnsTheCreditOfThatAgentAlone_FromItsTimeOn()
    {
        CallEvent[] calls = [.. ((CallEvent[])[Whole(Main, Small), Whole(Helper, Small), Whole(Main, Small), Whole(Helper, Small)]).Select(Timed)];
        var compacted = Agent(Main) with { Compacted = true, At = Start.AddMinutes(1.5) };

        Assert.Equal([1_000, 1_000, 1_000, 0], Baselines(Settled(calls, [compacted])));
    }

    [Fact]
    public void Compaction_OfTheAnswersOfAnotherConversation_ChangesNothing()
    {
        CallEvent[] calls = [Timed(Whole(Main, Small), 0), Timed(Whole(Main, Small), 1)];

        Assert.Equal([1_000, 0], Baselines(Settled(calls, [Agent(Main) with { Session = "another", Compacted = true, At = Start.AddSeconds(90) }])));
    }

    [Fact]
    public void CallStoredBeforeAgentsWereKnown_IsNotMeasured_ButABuildIs()
    {
        var read = Call(Main) with { BaselineCharacters = 0, BaselineTokens = 0, RoundTrips = 9 };
        var build = Call(Main) with { Tool = "build", BaselineCharacters = 8_000, BaselineTokens = 2_000, RoundTrips = 1 };
        var calls = Settled(read, build);

        Assert.Equal([null, 2_000], Baselines(calls));
        Assert.Equal([0, 1], calls.Select(static entry => entry.Call.RoundTrips));
        Assert.All(calls, static entry => Assert.False(entry.Unattributed));
    }

    [Theory]
    [InlineData("""{"hook_event_name":"PostToolBatch","session_id":"s","tool_calls":[{"tool_name":"mcp__terse-sharp__read_text","tool_use_id":"a"},{"tool_name":"Bash","tool_use_id":"b"},{"tool_name":"mcp__terse__build","tool_use_id":"c"}]}""", "s//a,c//")]
    [InlineData("""{"hook_event_name":"PostToolBatch","session_id":"s","agent_id":"x","agent_type":"fork","tool_calls":[{"tool_name":"mcp__terse-sharp__read_text","tool_use_id":"a"}]}""", "s/x/a/fork/")]
    [InlineData("""{"hook_event_name":"SessionStart","source":"compact","session_id":"s","agent_id":"x"}""", "s/x///compacted")]
    [InlineData("""{"hook_event_name":"SessionStart","source":"resume","session_id":"s"}""", null)]
    [InlineData("""{"hook_event_name":"PostToolBatch","session_id":"s","tool_calls":[{"tool_name":"Bash","tool_use_id":"b"}]}""", null)]
    [InlineData("""{"hook_event_name":"PostToolBatch","tool_calls":[{"tool_name":"mcp__terse-sharp__read_text","tool_use_id":"a"}]}""", null)]
    [InlineData("[]", null)]
    public void Hook_NamesTheAgentOfEveryTerseCall_AndACompaction(string payload, string? expected)
    {
        var agent = AgentRecorder.Described(payload, Start);

        Assert.Equal(expected, agent is null ? null : $"{agent.Session}/{agent.Agent}/{string.Join(',', agent.Calls)}/{(agent.Forked ? "fork" : "")}/{(agent.Compacted ? "compacted" : "")}");
    }

    private static IEnumerable<long?> Baselines(IEnumerable<IndexedCall> calls) => calls.Select(static entry => entry.Call.BaselineTokens);

    private static IndexedCall[] Settled(params CallEvent[] calls) => Settled(calls, []);

    private static IndexedCall[] Settled(CallEvent[] calls, AgentEvent[] more, DateTimeOffset cleared = default)
    {
        CallEvent[] named = [.. calls.Select(static (call, index) => call with { CallId = "call" + index, Client = call.Client })];

        return [.. AgentLedger.Settled([.. named.Select(static (call, index) => new IndexedCall(index, call, default))], [.. named.Where(static call => call.Client is not Unknown).Select(static call => Agent(call.Client) with { Calls = [call.CallId ?? string.Empty] }), .. more], cleared)];
    }

    private static AgentEvent Agent(string agent) => new(Start, AgentEvent.Shared, "conversation") { Agent = agent, Forked = agent is Fork };

    private static CallEvent Timed(CallEvent call, int index) => call with { At = Start.AddMinutes(index) };

    private static CallEvent Whole(string agent, params SeenFile[] files) => Call(agent) with { Files = [.. files] };

    private static CallEvent Part(string agent, int tokens, params SeenFile[] files) =>
        Whole(agent, [.. files.Select(file => file with { ReturnedTokens = tokens, ReturnedCharacters = tokens * 4 })]) with { Partial = true };

    private static CallEvent Clipped(string agent, int tokens, SeenFile file) => Part(agent, tokens, file with { Clipped = true }) with { Partial = false };

    private static CallEvent Call(string agent) => new(Start, "/work/shop", "server", "read_text", "ok")
    {
        Client = agent,
        Version = "1",
        Milliseconds = 1,
        InputCharacters = 4,
        OutputCharacters = 400,
        OutputTokens = 100,
    };
}
