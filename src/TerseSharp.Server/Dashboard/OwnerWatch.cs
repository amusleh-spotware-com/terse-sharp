namespace TerseSharp.Server.Dashboard;

internal static class OwnerWatch
{
    public const string Variable = "TERSE_DASHBOARD_OWNER";
    public const string Input = "stdin";

    public static async Task RunAsync(DashboardHost host, CancellationToken cancellationToken)
    {
        if (Environment.GetEnvironmentVariable(Variable) is not Input)
        {
            await host.RunAsync(cancellationToken).ConfigureAwait(false);

            return;
        }

        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await using var owner = Console.OpenStandardInput();

        await Task.WhenAll(host.RunAsync(stopping.Token), StoppedAsync(owner, stopping)).ConfigureAwait(false);
    }

    private static async Task StoppedAsync(Stream owner, CancellationTokenSource stopping)
    {
        if (await ClosedAsync(owner, stopping.Token).ConfigureAwait(false))
            await stopping.CancelAsync().ConfigureAwait(false);
    }

    private static async Task<bool> ClosedAsync(Stream owner, CancellationToken cancellationToken)
    {
        try
        {
            await owner.CopyToAsync(Stream.Null, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
