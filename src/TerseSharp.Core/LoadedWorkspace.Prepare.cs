namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    internal Task Preparing { get; private set; } = Task.CompletedTask;

    public void Prepare()
    {
        lock (leaseGate)
        {
            if (retired || !Preparing.IsCompleted)
                return;

            var cancellationToken = warmingCancellation.Token;

            Preparing = QuietlyAsync(Task.Run(() => Indexes.Words.OfAsync(Solution, cancellationToken).AsTask(), CancellationToken.None));
        }
    }
}
