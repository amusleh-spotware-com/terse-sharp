namespace TerseSharp.UnitTests;

internal static class AspNetStubs
{
    public const string Usings = "using System; using System.Collections.Generic; using System.IO; using System.Net.Http; using System.Security.Claims; using System.Threading; using System.Threading.Tasks; using App; using Microsoft.AspNetCore.Builder; using Microsoft.AspNetCore.Http; using Microsoft.AspNetCore.Mvc; using Microsoft.AspNetCore.SignalR; using Microsoft.Extensions.Configuration; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Hosting; using Microsoft.Extensions.Options;\n";

    public const string Web = """
        using System; using System.Collections.Generic; using System.IO; using System.Threading; using System.Threading.Tasks;
        namespace Microsoft.AspNetCore.Http
        {
            public delegate Task RequestDelegate(HttpContext context);
            public interface IResult { }
            public interface IHeaderDictionary : IDictionary<string, string> { string? ETag { get; set; } }
            public abstract class HttpRequest { public string Path { get; set; } = ""; }
            public abstract class HttpResponse
            {
                public IHeaderDictionary Headers => null!;
                public Stream Body { get; set; } = null!;
                public bool HasStarted => false;
                public int StatusCode { get; set; }
                public void OnStarting(Func<Task> work) { }
            }
            public abstract class HttpContext { public HttpRequest Request => null!; public HttpResponse Response => null!; public string TraceIdentifier => ""; }
            public static class HeaderDictionaryExtensions { public static void Append(this IHeaderDictionary headers, string key, string value) { } }
            public static class HttpResponseWritingExtensions { public static Task WriteAsync(this HttpResponse response, string text, CancellationToken token = default) => Task.CompletedTask; }
            public static class HttpResponseJsonExtensions { public static Task WriteAsJsonAsync<T>(this HttpResponse response, T value, CancellationToken token = default) => Task.CompletedTask; }
            public static class Results
            {
                public static IResult Ok(object? value = null) => null!;
                public static IResult Ok<T>(T? value) => null!;
                public static IResult BadRequest(object? error = null) => null!;
                public static IResult Stream(Stream stream, string? contentType = null) => null!;
            }
            public static class TypedResults { public static IResult Ok<T>(T? value) => null!; }
            [AttributeUsage(AttributeTargets.Parameter)] public sealed class AsParametersAttribute : Attribute { }
        }
        namespace Microsoft.AspNetCore.Routing { public interface IEndpointRouteBuilder { } }
        namespace Microsoft.AspNetCore.Cors.Infrastructure
        {
            public class CorsPolicyBuilder
            {
                public CorsPolicyBuilder SetIsOriginAllowed(Func<string, bool> test) => this;
                public CorsPolicyBuilder WithOrigins(params string[] origins) => this;
                public CorsPolicyBuilder AllowAnyHeader() => this;
                public CorsPolicyBuilder AllowCredentials() => this;
            }
        }
        namespace Microsoft.AspNetCore.Builder
        {
            using Microsoft.AspNetCore.Cors.Infrastructure; using Microsoft.AspNetCore.Http; using Microsoft.AspNetCore.Routing; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Hosting;
            public interface IApplicationBuilder { }
            public sealed class WebApplication : IApplicationBuilder, IEndpointRouteBuilder { public IHostEnvironment Environment => null!; }
            public sealed class WebApplicationBuilder { public IServiceCollection Services => null!; public WebApplication Build() => new(); }
            public sealed class RouteHandlerBuilder { }
            public static class AuthAppBuilderExtensions { public static IApplicationBuilder UseAuthentication(this IApplicationBuilder app) => app; }
            public static class AuthorizationAppBuilderExtensions { public static IApplicationBuilder UseAuthorization(this IApplicationBuilder app) => app; }
            public static class AntiforgeryApplicationBuilderExtensions { public static IApplicationBuilder UseAntiforgery(this IApplicationBuilder app) => app; }
            public static class RateLimiterApplicationBuilderExtensions { public static IApplicationBuilder UseRateLimiter(this IApplicationBuilder app) => app; }
            public static class EndpointRoutingApplicationBuilderExtensions { public static IApplicationBuilder UseRouting(this IApplicationBuilder app) => app; }
            public static class CorsMiddlewareExtensions
            {
                public static IApplicationBuilder UseCors(this IApplicationBuilder app) => app;
                public static IApplicationBuilder UseCors(this IApplicationBuilder app, Action<CorsPolicyBuilder> configure) => app;
            }
            public static class UseExtensions
            {
                public static IApplicationBuilder Use(this IApplicationBuilder app, Func<HttpContext, RequestDelegate, Task> middleware) => app;
                public static IApplicationBuilder Use(this IApplicationBuilder app, Func<HttpContext, Func<Task>, Task> middleware) => app;
            }
            public static class EndpointRouteBuilderExtensions
            {
                public static RouteHandlerBuilder MapGet(this IEndpointRouteBuilder endpoints, string pattern, Delegate handler) => new();
                public static RouteHandlerBuilder MapPost(this IEndpointRouteBuilder endpoints, string pattern, Delegate handler) => new();
            }
            public static class RateLimiterEndpointConventionBuilderExtensions { public static T RequireRateLimiting<T>(this T builder, string policy) => builder; }
        }
        namespace Microsoft.AspNetCore.Mvc
        {
            using Microsoft.AspNetCore.Http;
            public interface IActionResult { }
            public abstract class ActionResult : IActionResult { }
            public class ObjectResult : ActionResult { }
            public class BadRequestResult : ActionResult { }
            public class FileStreamResult(Stream stream, string contentType) : ActionResult { public Stream Source => stream; public string Kind => contentType; }
            public sealed class ActionNameAttribute(string name) : Attribute { public string Name => name; }
            public class JsonOptions { }
            public abstract class ControllerBase
            {
                public HttpContext HttpContext => null!;
                public HttpRequest Request => null!;
                public ObjectResult Ok(object? value) => new();
                public BadRequestResult BadRequest() => new();
                public FileStreamResult File(Stream stream, string contentType) => new(stream, contentType);
                public ActionResult File(byte[] bytes, string contentType) => new ObjectResult();
                public ObjectResult CreatedAtAction(string? action, object? value) => new();
                public ObjectResult CreatedAtAction(string? action, object? route, object? value) => new();
            }
            public abstract class Controller : ControllerBase { public ActionResult Json(object? data) => new ObjectResult(); }
        }
        namespace Microsoft.AspNetCore.SignalR
        {
            public abstract class Hub { public virtual Task OnConnectedAsync() => Task.CompletedTask; }
            public sealed class HubMethodNameAttribute(string name) : Attribute { public string Name => name; }
        }
        """;

    public const string Extensions = """
        using System; using System.Net.Http; using System.Threading; using System.Threading.Tasks;
        namespace Microsoft.Extensions.Options
        {
            public interface IOptionsSnapshot<out T> { T Value { get; } }
            public interface IOptionsMonitor<out T> { T CurrentValue { get; } }
            public class OptionsBuilder<T> { public OptionsBuilder<T> Validate(Func<T, bool> test) => this; }
        }
        namespace Microsoft.Extensions.Configuration
        {
            public interface IConfiguration { string? this[string key] { get; } IConfigurationSection GetSection(string key); }
            public interface IConfigurationSection : IConfiguration { string? Value { get; } }
            public static class ConfigurationExtensions { public static bool Exists(this IConfigurationSection? section) => section?.Value is not null; }
        }
        namespace Microsoft.Extensions.Hosting
        {
            public interface IHostEnvironment { }
            public static class HostEnvironmentEnvExtensions { public static bool IsDevelopment(this IHostEnvironment environment) => true; }
            public interface IHostedService { Task StartAsync(CancellationToken token); Task StopAsync(CancellationToken token); }
            public abstract class BackgroundService : IHostedService
            {
                protected abstract Task ExecuteAsync(CancellationToken stoppingToken);
                public virtual Task StartAsync(CancellationToken token) => ExecuteAsync(token);
                public virtual Task StopAsync(CancellationToken token) => Task.CompletedTask;
            }
        }
        namespace Microsoft.Extensions.DependencyInjection
        {
            using Microsoft.Extensions.Hosting; using Microsoft.Extensions.Options;
            public interface IServiceCollection { }
            public interface IHttpClientBuilder { }
            public static class ServiceProviderServiceExtensions { public static T GetRequiredService<T>(this IServiceProvider provider) => default!; }
            public static class ServiceCollectionServiceExtensions
            {
                public static IServiceCollection AddSingleton<T>(this IServiceCollection services) => services;
                public static IServiceCollection AddSingleton<TService, T>(this IServiceCollection services) => services;
                public static IServiceCollection AddScoped<T>(this IServiceCollection services) => services;
                public static IServiceCollection AddScoped<TService, T>(this IServiceCollection services) => services;
                public static IServiceCollection AddTransient<T>(this IServiceCollection services) => services;
            }
            public static class ServiceCollectionHostedServiceExtensions
            {
                public static IServiceCollection AddHostedService<T>(this IServiceCollection services) where T : class, IHostedService => services;
                public static IServiceCollection AddHostedService<T>(this IServiceCollection services, Func<IServiceProvider, T> make) where T : class, IHostedService => services;
            }
            public static class HttpClientFactoryServiceCollectionExtensions
            {
                public static IHttpClientBuilder AddHttpClient<T>(this IServiceCollection services, Action<HttpClient> configure) => null!;
                public static IHttpClientBuilder AddHttpClient<TService, T>(this IServiceCollection services, Action<HttpClient> configure) => null!;
            }
            public static class OptionsServiceCollectionExtensions
            {
                public static OptionsBuilder<T> AddOptions<T>(this IServiceCollection services) => new();
                public static IServiceCollection Configure<T>(this IServiceCollection services, Action<T> configure) => services;
            }
            public static class OptionsBuilderDataAnnotationsExtensions { public static OptionsBuilder<T> ValidateDataAnnotations<T>(this OptionsBuilder<T> builder) => builder; }
            public static class OptionsBuilderExtensions { public static OptionsBuilder<T> ValidateOnStart<T>(this OptionsBuilder<T> builder) => builder; }
            public static class HttpJsonServiceExtensions { }
            public static class MvcServiceCollectionExtensions { public static IServiceCollection AddControllers(this IServiceCollection services) => services; }
        }
        namespace Microsoft.EntityFrameworkCore { public class DbContext { public int SaveChanges() => 0; } }
        """;

    public const string App = """
        namespace App;
        public sealed class Shop : Microsoft.EntityFrameworkCore.DbContext { }
        public sealed class MailOptions { public string Host { get; set; } = ""; }
        public interface IApi { }
        public sealed class Api : IApi { }
        public sealed class FakeApi : IApi { }
        public interface IWorker { }
        public sealed class Worker : Microsoft.Extensions.Hosting.BackgroundService, IWorker { protected override System.Threading.Tasks.Task ExecuteAsync(System.Threading.CancellationToken token) => System.Threading.Tasks.Task.Delay(1, token); }
        public sealed record SearchFilter(string? Text, int Page);
        public sealed record PointQuery(int X) { public static bool TryParse(string text, out PointQuery? point) { point = new(1); return true; } }
        public sealed record Clock(int Hour);
        public sealed class OrderFilter { public string Name { get; set; } = ""; }
        """;
}
