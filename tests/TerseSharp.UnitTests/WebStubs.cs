namespace TerseSharp.UnitTests;

internal static class WebStubs
{
    public const string LocalTest = "namespace Microsoft.AspNetCore.Http.HttpResults { public sealed class RedirectHttpResult { public static bool IsLocalUrl(string? url) => true; } }";

    public static string Controller(string member) => $$"""
        using System; using System.Collections.Generic; using System.ComponentModel.DataAnnotations; using System.IO; using System.IO.Compression; using System.Linq; using System.Net.Http; using System.Net.Http.Json; using System.Text.Encodings.Web; using System.Text.Json; using System.Threading.Tasks;
        using App; using Blazored.LocalStorage; using Microsoft.AspNetCore.Authentication.JwtBearer; using Microsoft.AspNetCore.Authorization; using Microsoft.AspNetCore.Builder; using Microsoft.AspNetCore.Components; using Microsoft.AspNetCore.Components.Server; using Microsoft.AspNetCore.DataProtection; using Microsoft.AspNetCore.Html;
        using Microsoft.AspNetCore.Http; using Microsoft.AspNetCore.Http.Features; using Microsoft.AspNetCore.HttpOverrides; using Microsoft.AspNetCore.Mvc; using Microsoft.AspNetCore.Mvc.RazorPages; using Microsoft.AspNetCore.Mvc.Rendering; using Microsoft.AspNetCore.Server.Kestrel.Core; using Microsoft.EntityFrameworkCore; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Hosting; using Microsoft.IdentityModel.Tokens; using Microsoft.JSInterop;
        public sealed class SampleController(Shop db, HttpClient client, IHostEnvironment environment) : ControllerBase
        {
            {{member}}
        }
        """;

    public const string Types = """
        using System; using System.Collections.Generic; using System.IO; using System.Net; using System.Threading.Tasks;
        namespace App
        {
            public sealed class Order { public int Id { get; set; } public string Name { get; set; } = ""; public int OwnerId { get; set; } }
            public sealed class Shop : Microsoft.EntityFrameworkCore.DbContext { public Microsoft.EntityFrameworkCore.DbSet<Order> Orders { get; } = new(); }
            public sealed class LoginModel { public string ReturnUrl { get; set; } = ""; }
            public sealed class ScanOptions { public int? MaxDepth { get; set; } public bool DetailedErrors { get; set; } }
        }
        namespace Blazored.LocalStorage { public interface ILocalStorageService { ValueTask SetItemAsync<T>(string key, T data); } }
        namespace Microsoft.Extensions.Primitives { public readonly struct StringValues { public static implicit operator string?(StringValues values) => ""; } }
        namespace Microsoft.Extensions.Hosting
        {
            public interface IHostEnvironment { }
            public static class HostEnvironmentEnvExtensions { public static bool IsDevelopment(this IHostEnvironment environment) => true; public static bool IsProduction(this IHostEnvironment environment) => true; }
        }
        namespace Microsoft.Extensions.DependencyInjection
        {
            public interface IServiceCollection { }
            public static class DataProtectionServiceCollectionExtensions { public static Microsoft.AspNetCore.DataProtection.IDataProtectionBuilder AddDataProtection(this IServiceCollection services) => null!; }
            public static class OptionsServiceCollectionExtensions { public static IServiceCollection Configure<T>(this IServiceCollection services, Action<T> configure) => services; }
        }
        namespace Microsoft.IdentityModel.Tokens { public sealed class TokenValidationParameters { public bool RequireSignedTokens { get; set; } = true; } }
        namespace Microsoft.JSInterop
        {
            public interface IJSRuntime { }
            public static class JSRuntimeExtensions { public static ValueTask InvokeVoidAsync(this IJSRuntime script, string identifier, params object?[]? args) => default; }
        }
        namespace Microsoft.EntityFrameworkCore
        {
            public class DbContext { public void Update(object entity) { } public int SaveChanges() => 0; public Task<int> SaveChangesAsync() => Task.FromResult(0); }
            public class DbSet<T> { public void Add(T entity) { } public void Update(T entity) { } }
            public class DbContextOptionsBuilder { public DbContextOptionsBuilder EnableSensitiveDataLogging(bool enabled = true) => this; }
        }
        namespace Microsoft.AspNetCore.Authentication.JwtBearer { public sealed class JwtBearerOptions { public bool RequireHttpsMetadata { get; set; } = true; } }
        namespace Microsoft.AspNetCore.Authorization { public class AuthorizeAttribute : Attribute { } public sealed class AllowAnonymousAttribute : Attribute { } }
        namespace Microsoft.AspNetCore.HttpOverrides { [Flags] public enum ForwardedHeaders { None = 0, XForwardedFor = 1 } }
        namespace Microsoft.AspNetCore.Html { public sealed class HtmlString(string? value) { public string? Value => value; } }
        namespace Microsoft.AspNetCore.Server.Kestrel.Core { public sealed class KestrelServerLimits { public long? MaxRequestBodySize { get; set; } } }
        namespace Microsoft.AspNetCore.DataProtection
        {
            public interface IDataProtectionBuilder { }
            public static class DataProtectionBuilderExtensions
            {
                public static IDataProtectionBuilder PersistKeysToFileSystem(this IDataProtectionBuilder builder, DirectoryInfo directory) => builder;
                public static IDataProtectionBuilder ProtectKeysWithCertificate(this IDataProtectionBuilder builder, string thumbprint) => builder;
            }
        }
        namespace Microsoft.AspNetCore.Components
        {
            public sealed class SupplyParameterFromQueryAttribute : Attribute { }
            public readonly struct MarkupString(string value) { public string Value => value; }
            public abstract class NavigationManager { public void NavigateTo(string uri, bool forceLoad = false) { } }
        }
        namespace Microsoft.AspNetCore.Components.Server { public sealed class CircuitOptions { public bool DetailedErrors { get; set; } } }
        namespace Microsoft.AspNetCore.Builder
        {
            using Microsoft.AspNetCore.HttpOverrides;
            public interface IApplicationBuilder { }
            public sealed class WebApplication : IApplicationBuilder { }
            public sealed class ForwardedHeadersOptions { public ForwardedHeaders ForwardedHeaders { get; set; } public IList<IPAddress> KnownProxies { get; } = []; public IList<IPNetwork> KnownIPNetworks { get; } = []; }
            public static class EndpointRouteBuilderExtensions { public static void MapGet(this WebApplication app, string pattern, Delegate handler) { } public static void MapPost(this WebApplication app, string pattern, Delegate handler) { } }
            public static class DeveloperExceptionPageExtensions { public static IApplicationBuilder UseDeveloperExceptionPage(this IApplicationBuilder app) => app; }
            public static class ForwardedHeadersExtensions { public static IApplicationBuilder UseForwardedHeaders(this IApplicationBuilder app, ForwardedHeadersOptions options) => app; }
        }
        namespace Microsoft.AspNetCore.Http
        {
            using Microsoft.Extensions.Primitives;
            public interface IResult { }
            public interface IQueryCollection { StringValues this[string key] { get; } }
            public interface IFormFile { string FileName { get; } long Length { get; } Stream OpenReadStream(); Task CopyToAsync(Stream target); }
            public abstract class HttpRequest { public IQueryCollection Query => null!; public Stream Body => null!; }
            public abstract class HttpResponse { public void Redirect(string location) { } }
            public static class HttpResponseWritingExtensions { public static Task WriteAsync(this HttpResponse response, string text) => Task.CompletedTask; }
            public static class Results
            {
                public static IResult Redirect(string url, bool permanent = false) => null!;
                public static IResult LocalRedirect(string url) => null!;
                public static IResult Content(string? content, string? contentType = null) => null!;
                public static IResult File(string path, string? contentType = null) => null!;
                public static IResult Problem(string? detail = null) => null!;
            }
        }
        namespace Microsoft.AspNetCore.Http.Features { public sealed class FormOptions { public long MultipartBodyLengthLimit { get; set; } } }
        namespace Microsoft.AspNetCore.Mvc
        {
            using Microsoft.AspNetCore.Http;
            public interface IActionResult { }
            public class ObjectResult : IActionResult { }
            public interface IUrlHelper { bool IsLocalUrl(string? url); }
            public sealed class NonActionAttribute : Attribute { }
            public sealed class FromServicesAttribute : Attribute { }
            public sealed class BindAttribute(params string[] include) : Attribute { public string[] Include => include; }
            public sealed class DisableRequestSizeLimitAttribute : Attribute { }
            public sealed class RequestSizeLimitAttribute(long bytes) : Attribute { public long Bytes => bytes; }
            public sealed class RequestFormLimitsAttribute : Attribute { public long MultipartBodyLengthLimit { get; set; } }
            public abstract class ControllerBase
            {
                public HttpRequest Request => null!;
                public HttpResponse Response => null!;
                public IUrlHelper Url => null!;
                public ObjectResult Ok(object? value = null) => new();
                public ObjectResult StatusCode(int code, object? value) => new();
                public ObjectResult Content(string content, string contentType) => new();
                public ObjectResult Redirect(string url) => new();
                public ObjectResult LocalRedirect(string url) => new();
                public ObjectResult PhysicalFile(string physicalPath, string contentType) => new();
            }
        }
        namespace Microsoft.AspNetCore.Mvc.RazorPages { public abstract class PageModel { public Microsoft.AspNetCore.Mvc.ObjectResult Redirect(string url) => new(); } }
        namespace Microsoft.AspNetCore.Mvc.Rendering { public interface IHtmlHelper { object Raw(string? value); } }
        """;
}
