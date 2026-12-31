using ModelContextProtocol.Server;

namespace TerseSharp.Server;

internal sealed class FirstRequest(Func<CancellationToken, Task> work, CancellationToken stopping)
{
    private int begun;

    public McpRequestHandler<TRequest, TResult> Filter<TRequest, TResult>(McpRequestHandler<TRequest, TResult> next) => (request, cancellationToken) =>
    {
        if (Interlocked.Exchange(ref begun, 1) is 0)
            _ = Task.Run(() => work(stopping), stopping);

        return next(request, cancellationToken);
    };
}
