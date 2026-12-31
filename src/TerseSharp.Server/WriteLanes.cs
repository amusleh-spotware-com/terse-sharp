namespace TerseSharp.Server;

internal sealed class WriteLanes
{
    private readonly Lock gate = new();
    private readonly List<WriteTurn> turns = [];

    public async Task<WriteTurn> EnterAsync(WriteScope scope, CancellationToken cancellationToken)
    {
        var (turn, earlier) = Queued(scope);

        try
        {
            await Task.WhenAll(earlier).WaitAsync(cancellationToken).ConfigureAwait(false);

            return turn;
        }
        catch (OperationCanceledException)
        {
            turn.Dispose();

            throw;
        }
    }

    internal void Leave(WriteTurn turn)
    {
        lock (gate)
            turns.Remove(turn);
    }

    private (WriteTurn Turn, Task[] Earlier) Queued(WriteScope scope)
    {
        lock (gate)
        {
            Task[] earlier = [.. turns.Where(turn => turn.Scope.Overlaps(scope)).Select(static turn => turn.Finished)];
            var turn = new WriteTurn(this, scope);

            turns.Add(turn);

            return (turn, earlier);
        }
    }
}
