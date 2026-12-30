using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace TerseSharp.Server.Dashboard;

internal sealed class HttpAsk(HttpListenerContext context)
{
    private const int MaxBodyBytes = 16 * 1024;

    private readonly HttpListenerRequest request = context.Request;

    public string Path { get; } = context.Request.Url?.AbsolutePath ?? "/";

    public bool IsApi => Path.StartsWith("/api/", StringComparison.Ordinal);

    public bool IsTooLarge => request.HasEntityBody && request.ContentLength64 is < 0 or > MaxBodyBytes;

    public bool AcceptsBrotli => request.Headers["Accept-Encoding"]?.Contains("br", StringComparison.OrdinalIgnoreCase) is true;

    public bool Addresses(string authority) =>
        string.Equals(request.UserHostName, authority, StringComparison.OrdinalIgnoreCase)
            && (request.Headers["Origin"] is not { Length: > 0 } origin || string.Equals(origin, "http://" + authority, StringComparison.OrdinalIgnoreCase));

    public bool Carries(ReadOnlySpan<byte> secret) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(request.Headers["Authorization"] ?? string.Empty), secret);

    public async Task<ApiRequest> ReadAsync(CancellationToken cancellationToken)
    {
        var body = new byte[Math.Max(0, request.ContentLength64)];

        await request.InputStream.ReadExactlyAsync(body, cancellationToken).ConfigureAwait(false);

        return new(request.HttpMethod, Path, request.QueryString, body);
    }
}
