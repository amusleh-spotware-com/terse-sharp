using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using TerseSharp.Dashboard.Contracts;

namespace TerseSharp.Dashboard.Services;

public enum Reach
{
    Answered,
    Refused,
    Unauthorized,
    Unreachable,
}

public sealed record ApiResult<T>(Reach Reach, T? Value, string Message) where T : class;

public sealed class ApiClient(HttpClient http, Browser browser)
{
    private string? token;

    public Task<ApiResult<T>> GetAsync<T>(string path, JsonTypeInfo<T> type, CancellationToken cancellationToken) where T : class =>
        SentAsync(() => new HttpRequestMessage(HttpMethod.Get, path), type, cancellationToken);

    public Task<ApiResult<TAnswer>> PostAsync<TBody, TAnswer>(string path, TBody body, JsonTypeInfo<TBody> bodyType, JsonTypeInfo<TAnswer> type, CancellationToken cancellationToken) where TAnswer : class =>
        SentAsync(() => new HttpRequestMessage(HttpMethod.Post, path) { Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, bodyType)) }, type, cancellationToken);

    private async Task<ApiResult<T>> SentAsync<T>(Func<HttpRequestMessage> ask, JsonTypeInfo<T> type, CancellationToken cancellationToken) where T : class
    {
        token ??= await browser.TokenAsync(cancellationToken);

        using var request = ask();

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        try
        {
            using var response = await http.SendAsync(request, cancellationToken);

            return response.IsSuccessStatusCode
                ? new(Reach.Answered, await response.Content.ReadFromJsonAsync(type, cancellationToken), string.Empty)
                : new(response.StatusCode is HttpStatusCode.Unauthorized ? Reach.Unauthorized : Reach.Refused, null, await FaultAsync(response, cancellationToken));
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return new(Reach.Unreachable, null, exception.Message);
        }
    }

    private static async Task<string> FaultAsync(HttpResponseMessage response, CancellationToken cancellationToken) =>
        (await response.Content.ReadFromJsonAsync(DashboardJson.Default.ApiFault, cancellationToken))?.Message ?? response.ReasonPhrase ?? string.Empty;
}
