using System.Net;

namespace TerseSharp.Server.Dashboard;

internal sealed record HttpAnswer(int Status, string Type, byte[] Body)
{
    private const string Never = "no-store";
    private const string Forever = "max-age=31536000, immutable";

    private string Caching { get; init; } = Never;

    private bool Packed { get; init; }

    public static HttpAnswer Json(ApiAnswer answer) => new(answer.Status, "application/json; charset=utf-8", answer.Body);

    public static async Task<HttpAnswer> AssetAsync(Asset asset, bool packed, CancellationToken cancellationToken) => new(
        200,
        asset.Type,
        packed
            ? await File.ReadAllBytesAsync(asset.Path, cancellationToken).ConfigureAwait(false)
            : await AssetFiles.PlainAsync(asset.Path, cancellationToken).ConfigureAwait(false))
    {
        Caching = asset.Fingerprinted ? Forever : Never,
        Packed = packed,
    };

    public async Task SendAsync(HttpListenerResponse response, string scriptHash, CancellationToken cancellationToken)
    {
        response.StatusCode = Status;
        response.ContentType = Type;
        response.ContentLength64 = Body.Length;

        foreach (var (name, value) in Headers(scriptHash))
            response.Headers[name] = value;

        await response.OutputStream.WriteAsync(Body, cancellationToken).ConfigureAwait(false);
        response.Close();
    }

    private IEnumerable<(string Name, string Value)> Headers(string scriptHash)
    {
        yield return ("Cache-Control", Caching);
        yield return ("Vary", "Accept-Encoding");
        yield return ("X-Content-Type-Options", "nosniff");
        yield return ("Referrer-Policy", "no-referrer");
        yield return ("Cross-Origin-Resource-Policy", "same-origin");
        yield return ("Content-Security-Policy", $"default-src 'none'; script-src 'self' 'wasm-unsafe-eval' 'sha256-{scriptHash}'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; base-uri 'self'; form-action 'none'; frame-ancestors 'none'");

        if (Packed)
            yield return ("Content-Encoding", "br");
    }
}
