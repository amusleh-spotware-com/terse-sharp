namespace TerseSharp.Core.Journal;

public sealed class TreeTurn;

internal sealed class TreeLedger(string root)
{
    private readonly Lock gate = new();

    private TreeWatch? watch;
    private TreeTurn turn = new();

    public TreeTurn? Turn()
    {
        if (!JournalSupport.IsAvailable)
            return null;

        lock (gate)
        {
            if (watch?.IsTouched() is not { } isTouched)
            {
                watch = TreeWatch.Start(root);
                isTouched = true;
            }

            if (isTouched)
                turn = new();

            return watch is { IsSettled: true } ? turn : null;
        }
    }
}
