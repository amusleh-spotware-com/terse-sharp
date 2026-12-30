using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace TerseSharp.DashboardTests;

public sealed class HostTests : IAsyncLifetime
{
    private const long MaxPayload = 3 * 1024 * 1024;

    private readonly DashboardHome home = new();
    private readonly HttpClient http = new();

    private DashboardProcess? process;

    private DashboardProcess Started => process ?? throw new InvalidOperationException("the dashboard is not running");

    public async ValueTask InitializeAsync()
    {
        await home.EnableAsync();
        await home.SeedAsync();
        process = await DashboardProcess.StartAsync(home.Path);
    }

    public ValueTask DisposeAsync()
    {
        http.Dispose();
        process?.Dispose();
        home.Dispose();

        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public async Task Api_WithoutTheKey_AnswersNothingButTheRefusal(string? key)
    {
        using var response = await SentAsync(HttpMethod.Get, "/api/overview", request => request.Headers.Authorization = key is null ? null : new AuthenticationHeaderValue("Bearer", key));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("open the address that terse dashboard printed", await TextAsync(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Request_ForAnotherHostName_IsRefused_SoAReboundNameReachesNothing()
    {
        using var response = await SentAsync(HttpMethod.Get, "/api/overview", request => request.Headers.Host = "evil.example:" + Started.Address.Port.ToString(CultureInfo.InvariantCulture));

        Assert.False(response.IsSuccessStatusCode);
        Assert.DoesNotContain("baseline", await TextAsync(response), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Request_FromAnotherOrigin_IsRefusedEvenWithTheKey()
    {
        using var response = await SentAsync(HttpMethod.Post, "/api/clear", static request =>
        {
            request.Headers.Add("Origin", "http://evil.example");
            request.Content = Body("{}");
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.NotEmpty(EventStorage.Files(home.Path));
    }

    [Theory]
    [InlineData("GET", "/api/nothing", 404)]
    [InlineData("GET", "/api/clear", 404)]
    [InlineData("POST", "/api/overview", 404)]
    [InlineData("GET", "/api/call?id=abc", 404)]
    [InlineData("GET", "/api/repository?repo=..%2F..%2Fetc", 404)]
    [InlineData("GET", "/missing.js", 404)]
    [InlineData("GET", "/api/overview?days=abc&repo=none", 200)]
    [InlineData("GET", "/api/calls?skip=-5&take=999999", 200)]
    public async Task Request_IsAnsweredWithItsStatus(string method, string path, int status)
    {
        using var response = await SentAsync(new HttpMethod(method), path, static _ => { });

        Assert.Equal(status, (int)response.StatusCode);
    }

    [Theory]
    [InlineData("/..%2F..%2Fterse.dll")]
    [InlineData("/%2e%2e/terse.dll")]
    [InlineData("/dashboard/../terse.dll")]
    public async Task Path_ThatClimbsOut_ReachesNoFile(string path)
    {
        using var response = await SentAsync(HttpMethod.Get, path, static _ => { });

        Assert.True(response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("/api/settings", "not json", 400)]
    [InlineData("/api/settings", "{\"enabled\":true,\"days\":0,\"megabytes\":64,\"capturedCharacters\":0}", 400)]
    [InlineData("/api/settings", "{\"enabled\":true,\"days\":30,\"megabytes\":2000,\"capturedCharacters\":0}", 400)]
    [InlineData("/api/settings", "{\"enabled\":true,\"days\":30,\"megabytes\":64,\"capturedCharacters\":-1}", 400)]
    [InlineData("/api/clear", "[", 400)]
    public async Task Post_WithABodyItCannotTake_ChangesNothing(string path, string body, int status)
    {
        using var response = await SentAsync(HttpMethod.Post, path, request => request.Content = Body(body));

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(DashboardSettings.Default with { Enabled = true }, await home.SettingsAsync());
        Assert.Equal(11, EventStorage.Files(home.Path).Length);
    }

    [Fact]
    public async Task Post_PastTheSizeLimit_IsRefused()
    {
        using var response = await SentAsync(HttpMethod.Post, "/api/clear", static request => request.Content = Body(new string(' ', 20_000)));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Clear_ForAFolderNameThatIsNotARepository_DeletesNothing()
    {
        using var response = await SentAsync(HttpMethod.Post, "/api/clear", static request => request.Content = Body("{\"repository\":\"..\"}"));

        Assert.Equal("{\"deleted\":0,\"kept\":0}", await TextAsync(response));
        Assert.Equal(11, EventStorage.Files(home.Path).Length);
    }

    [Fact]
    public async Task Page_CarriesAPolicyThatAllowsOnlyItsOwnFiles()
    {
        using var response = await SentAsync(HttpMethod.Get, "/", static _ => { });
        var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));

        Assert.StartsWith("default-src 'none'; script-src 'self' 'wasm-unsafe-eval' 'sha256-", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task Assets_AreServedAlikeWithAndWithoutBrotli_AndStayLight()
    {
        var folder = Path.Join(Path.GetDirectoryName(DashboardProcess.Assembly), "dashboard");
        string[] files = [.. Directory.EnumerateFiles(folder, "*.br", SearchOption.AllDirectories)];

        Assert.InRange(files.Sum(static file => new FileInfo(file).Length), 1, MaxPayload);

        foreach (var file in files)
        {
            var path = "/" + Path.GetRelativePath(folder, file).Replace('\\', '/')[..^3];
            using var packed = await SentAsync(HttpMethod.Get, path, static request => request.Headers.AcceptEncoding.ParseAdd("gzip, br"));
            using var plain = await SentAsync(HttpMethod.Get, path, static _ => { });

            Assert.Equal("br", Assert.Single(packed.Content.Headers.ContentEncoding));
            Assert.Empty(plain.Content.Headers.ContentEncoding);
            Assert.Equal(await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken), await packed.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
            Assert.Equal(await AssetFiles.PlainAsync(file, TestContext.Current.CancellationToken), await plain.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
            Assert.NotEqual("application/octet-stream", plain.Content.Headers.ContentType?.MediaType);
        }
    }

    private static ByteArrayContent Body(string text) => new(Encoding.UTF8.GetBytes(text));

    private static Task<string> TextAsync(HttpResponseMessage response) => response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

    private async Task<HttpResponseMessage> SentAsync(HttpMethod method, string path, Action<HttpRequestMessage> shape)
    {
        using var request = new HttpRequestMessage(method, new Uri($"http://{Started.Address.Authority}{path}", new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true }));

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Started.Key);
        shape(request);

        return await http.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
