namespace TerseSharp.Server;

internal sealed class WriteTurn(WriteLanes lanes, WriteScope scope) : IDisposable
{
    private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public WriteScope Scope => scope;

    public Task Finished => finished.Task;

    public void Dispose()
    {
        lanes.Leave(this);
        finished.TrySetResult();
    }
}
