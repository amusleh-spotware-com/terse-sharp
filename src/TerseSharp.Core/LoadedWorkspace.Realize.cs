using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    internal void BeginRealizing(ProjectId project)
    {
        lock (leaseGate)
        {
            if (retired)
                return;

            var cancellationToken = warmingCancellation.Token;

            _ = QuietlyAsync(Task.Run(() => RealizeOneAsync(project, diagnose: false, cancellationToken), cancellationToken));
        }
    }
}
