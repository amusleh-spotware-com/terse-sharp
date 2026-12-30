using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GitCollisionTests
{
    private static readonly ProcessRun Collided = new(128, "", 5, StandardError: "error: short read while indexing src/Order.cs\nfatal: cannot hash src/Order.cs\n");
    private static readonly ProcessRun Answered = new(0, "", 5, StandardOutput: "diff");

    [Fact]
    public void Answer_ForAShortRead_IsFileLockedAndNamesTheFile()
    {
        var error = GitRunner.Answer(Collided).Error!;

        Assert.Equal(TerseErrorCode.FileLocked, error.Code);
        Assert.Contains("short read while indexing src/Order.cs", error.Message, StringComparison.Ordinal);
        Assert.Contains("the arguments were fine", error.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetriedAsync_AfterOneShortRead_AnswersTheSecondRun()
    {
        var (run, calls) = await RunAsync(Collided, Answered);

        Assert.Equal("diff", run.StandardOutput);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task RetriedAsync_AfterTwoShortReads_StopsAndKeepsTheFailure()
    {
        var (run, calls) = await RunAsync(Collided, Collided, Answered);

        Assert.Same(Collided, run);
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task RetriedAsync_ForAnyOtherAnswer_RunsGitOnce()
    {
        Assert.Equal(1, (await RunAsync(Answered, Answered)).Calls);
        Assert.Equal(1, (await RunAsync(new(128, "", 5, StandardError: "fatal: bad revision 'nope'\n"), Answered)).Calls);
        Assert.Equal(1, (await RunAsync(new(0, "", 5, StandardOutput: "+short read", StandardError: "warning: short read"), Answered)).Calls);
        Assert.Equal(1, (await RunAsync(Collided with { Stopped = true }, Answered)).Calls);
    }

    private static async Task<(ProcessRun Run, int Calls)> RunAsync(params ProcessRun[] runs)
    {
        var calls = 0;
        var run = await GitCollision.RetriedAsync(() => Task.FromResult(runs[calls++]));

        return (run, calls);
    }
}
