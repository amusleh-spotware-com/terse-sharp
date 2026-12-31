using System.Text.Json;
using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class WriteLanesTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "terse-lanes");
    private static readonly WriteScope First = new([Path.Combine(Root, "first")]);
    private static readonly WriteScope Second = new([Path.Combine(Root, "second")]);
    private static readonly WriteScope InsideFirst = new([Path.Combine(Root, "first", "nested")]);

    [Fact]
    public async Task EnterAsync_ForAnotherWorkspace_DoesNotWait_AndForTheSameOneWaitsInOrder()
    {
        var lanes = new WriteLanes();
        var writing = await lanes.EnterAsync(First, TestContext.Current.CancellationToken);
        var second = lanes.EnterAsync(First, TestContext.Current.CancellationToken);
        var third = lanes.EnterAsync(InsideFirst, TestContext.Current.CancellationToken);

        (await lanes.EnterAsync(Second, TestContext.Current.CancellationToken)).Dispose();

        Assert.False(second.IsCompleted);
        Assert.False(third.IsCompleted);

        writing.Dispose();

        var next = await second;

        Assert.False(third.IsCompleted);

        next.Dispose();
        (await third).Dispose();
    }

    [Fact]
    public async Task EnterAsync_ForAWriteThatMayTouchEverything_WaitsForAllAndHoldsUpAll()
    {
        var lanes = new WriteLanes();
        var writing = await lanes.EnterAsync(First, TestContext.Current.CancellationToken);
        var everything = lanes.EnterAsync(WriteScope.Everything, TestContext.Current.CancellationToken);
        var second = lanes.EnterAsync(Second, TestContext.Current.CancellationToken);

        Assert.False(everything.IsCompleted);
        Assert.False(second.IsCompleted);

        writing.Dispose();
        (await everything).Dispose();
        (await second).Dispose();
    }

    [Fact]
    public async Task EnterAsync_CancelledWhileWaiting_LeavesTheQueue()
    {
        using var cancelled = new CancellationTokenSource();
        var lanes = new WriteLanes();
        var writing = await lanes.EnterAsync(First, TestContext.Current.CancellationToken);
        var waiting = lanes.EnterAsync(First, cancelled.Token);

        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        writing.Dispose();

        (await lanes.EnterAsync(First, TestContext.Current.CancellationToken)).Dispose();
    }

    [Fact]
    public void Of_WithNothingToTellTheWorkspaceBy_IsEverything()
    {
        using var registry = new WorkspaceRegistry(1, watch: false);

        Assert.Equal(WriteScope.Everything, WriteScope.Of(registry, null));
        Assert.Equal(WriteScope.Everything, WriteScope.Of(registry, new Dictionary<string, JsonElement> { ["path"] = JsonElement.Parse("\"src/A.cs\"") }));
    }
}
