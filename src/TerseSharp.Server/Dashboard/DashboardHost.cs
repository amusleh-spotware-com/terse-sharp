using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace TerseSharp.Server.Dashboard;

internal sealed class DashboardHost : IDisposable
{
    public const int DefaultPort = 24290;

    private const int PortsTried = 20;
    private const int TokenBytes = 32;
    private const string Scheme = "Bearer ";

    private static readonly TimeSpan LimitEvery = TimeSpan.FromMinutes(1);

    private readonly HttpListener listener;
    private readonly AssetFiles assets;
    private readonly DashboardApi api;
    private readonly byte[] secret;
    private readonly string authority;

    private DashboardHost(HttpListener listener, int port, AssetFiles assets, DashboardApi api)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

        this.listener = listener;
        this.assets = assets;
        this.api = api;
        secret = Encoding.UTF8.GetBytes(Scheme + token);
        authority = string.Create(CultureInfo.InvariantCulture, $"localhost:{port}");
        Address = $"http://{authority}/#{token}";
    }

    public string Address { get; }

    public static DashboardHost? Started(int? port, AssetFiles assets, string home, TimeProvider clock)
    {
        foreach (var candidate in port is { } wanted ? [wanted] : Enumerable.Range(DefaultPort, PortsTried))
        {
            if (Listening(candidate) is { } listener)
                return new(listener, candidate, assets, new DashboardApi(home, clock));
        }

        return null;
    }

    public void Dispose()
    {
        listener.Close();
        api.Dispose();
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var stopping = cancellationToken.Register(listener.Stop);

        await Task.WhenAll(AcceptAsync(cancellationToken), LimitAsync(cancellationToken)).ConfigureAwait(false);
    }

    private static HttpListener? Listening(int port)
    {
        var listener = new HttpListener();

        listener.Prefixes.Add(string.Create(CultureInfo.InvariantCulture, $"http://localhost:{port}/"));

        try
        {
            listener.Start();

            return listener;
        }
        catch (HttpListenerException)
        {
            listener.Close();

            return null;
        }
    }

    private async Task LimitAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(LimitEvery);

        while (await TickedAsync(timer, cancellationToken).ConfigureAwait(false))
        {
            try
            {
                await api.LimitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await Console.Error.WriteLineAsync(("terse dashboard limits not applied: " + exception.Message).AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task<bool> TickedAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }

    private async Task AcceptAsync(CancellationToken cancellationToken)
    {
        HashSet<Task> serving = [];

        while (await NextAsync(cancellationToken).ConfigureAwait(false) is { } context)
        {
            serving.RemoveWhere(static task => task.IsCompleted);
            serving.Add(ServeAsync(context, cancellationToken));
        }

        await Task.WhenAll(serving).ConfigureAwait(false);
    }

    private async Task<HttpListenerContext?> NextAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await listener.GetContextAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException or InvalidOperationException)
        {
            return cancellationToken.IsCancellationRequested || !listener.IsListening ? null : await NextAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ServeAsync(HttpListenerContext context, CancellationToken cancellationToken)
    {
        try
        {
            var answer = await AnswerAsync(new(context), cancellationToken).ConfigureAwait(false);

            await answer.SendAsync(context.Response, assets.ScriptHash, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            context.Response.Abort();
        }
    }

    private async Task<HttpAnswer> AnswerAsync(HttpAsk ask, CancellationToken cancellationToken) => ask switch
    {
        _ when !ask.Addresses(authority) => HttpAnswer.Json(ApiAnswer.Fault(403, "this address is not served")),
        { IsApi: false } => await AssetAsync(ask, cancellationToken).ConfigureAwait(false),
        _ when !ask.Carries(secret) => HttpAnswer.Json(ApiAnswer.Fault(401, "open the address that terse dashboard printed")),
        { IsTooLarge: true } => HttpAnswer.Json(ApiAnswer.Fault(413, "the request is too large")),
        _ => HttpAnswer.Json(await api.AnswerAsync(await ask.ReadAsync(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false)),
    };

    private async Task<HttpAnswer> AssetAsync(HttpAsk ask, CancellationToken cancellationToken) =>
        (assets.Find(ask.Path) ?? (Path.HasExtension(ask.Path) ? null : assets.Find(AssetFiles.Index))) is { } asset
            ? await HttpAnswer.AssetAsync(asset, ask.AcceptsBrotli, cancellationToken).ConfigureAwait(false)
            : HttpAnswer.Json(ApiAnswer.Fault(404, "no such file"));
}
