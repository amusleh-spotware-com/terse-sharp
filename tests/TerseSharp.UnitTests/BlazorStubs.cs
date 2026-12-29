namespace TerseSharp.UnitTests;

internal static class BlazorStubs
{
    public const string Usings = """
        global using System;
        global using System.Collections.Generic;
        global using System.Threading.Tasks;
        global using Microsoft.AspNetCore.Authorization;
        global using Microsoft.AspNetCore.Components;
        global using Microsoft.AspNetCore.Components.Forms;
        global using Microsoft.AspNetCore.Components.Rendering;
        global using Microsoft.AspNetCore.Http;
        global using Microsoft.AspNetCore.Identity;
        global using Microsoft.AspNetCore.SignalR.Client;
        global using Microsoft.EntityFrameworkCore;
        global using Microsoft.Extensions.Localization;
        global using Microsoft.JSInterop;
        global using Stub;
        """;

    public const string Browser = "namespace Microsoft.AspNetCore.Components.WebAssembly.Hosting { public sealed class WebAssemblyHostBuilder { } }";

    public const string Types = """
        namespace Stub
        {
            public sealed class Shop : DbContext { }
            public sealed record Key(int Id);
            public sealed class InteractiveAttribute : RenderModeAttribute { }
            public class Entry { public string Name { get; set; } = ""; }
            public class Ruled { [System.ComponentModel.DataAnnotations.Required] public string Name { get; set; } = ""; }
            public class Shown { [System.ComponentModel.DataAnnotations.DataType("text")] public string Name { get; set; } = ""; }
        }
        namespace Microsoft.AspNetCore.Authorization { public class AuthorizeAttribute : Attribute { } }
        namespace Microsoft.AspNetCore.Http { public abstract class HttpContext { } }
        namespace Microsoft.AspNetCore.Identity { public class SignInManager<TUser> { } }
        namespace Microsoft.AspNetCore.SignalR.Client
        {
            public sealed class HubConnection { }
            public static class HubConnectionExtensions { public static IDisposable On<T>(this HubConnection hub, string method, Action<T> handler) => throw new NotSupportedException(); }
        }
        namespace Microsoft.EntityFrameworkCore { public class DbContext { } public interface IDbContextFactory<TContext> where TContext : DbContext { } }
        namespace Microsoft.Extensions.Localization
        {
            public class LocalizedString { public string Value => ""; }
            public interface IStringLocalizer { LocalizedString this[string name] { get; } }
        }
        namespace Microsoft.JSInterop
        {
            public interface IJSRuntime { }
            public interface IJSInProcessRuntime : IJSRuntime { }
            public static class JSRuntimeExtensions { public static ValueTask InvokeVoidAsync(this IJSRuntime script, string identifier) => default; }
        }
        namespace Microsoft.AspNetCore.Components.Rendering
        {
            public sealed class RenderTreeBuilder { public void SetKey(object? value) { } public void AddAttribute(int sequence, string name, object? value) { } }
        }
        namespace Microsoft.AspNetCore.Components.Forms
        {
            public sealed class EditContext { }
            public class EditForm : ComponentBase { }
            public class InputText : ComponentBase { }
            public class AntiforgeryToken : ComponentBase { }
            public class DataAnnotationsValidator : ComponentBase { }
        }
        namespace Microsoft.AspNetCore.Components
        {
            public interface IComponent { }
            public abstract class RenderModeAttribute : Attribute { }
            public sealed class InteractiveServerRenderMode(bool prerender = true) { public bool Prerender => prerender; }
            public sealed class ParameterAttribute : Attribute { public bool CaptureUnmatchedValues { get; set; } }
            public sealed class InjectAttribute : Attribute { }
            public sealed class CascadingParameterAttribute : Attribute { }
            public sealed class PersistentStateAttribute : Attribute { }
            public sealed class SupplyParameterFromFormAttribute : Attribute { }
            public sealed class RouteAttribute(string template) : Attribute { public string Template => template; }
            public readonly struct ElementReference { public ValueTask FocusAsync() => default; }
            public readonly struct MarkupString(string value) { public string Value => value; public static explicit operator MarkupString(string value) => new(value); }
            public readonly struct EventCallback { public static readonly EventCallbackFactory Factory = new(); }
            public readonly struct EventCallback<TValue> { }
            public sealed class EventCallbackFactory { public EventCallback<TValue> Create<TValue>(object receiver, Action callback) => default; }
            public class NavigationException : Exception { }
            public abstract class NavigationManager { public void NavigateTo(string uri) { } }
            public abstract class ComponentBase : IComponent
            {
                public virtual Task SetParametersAsync(object parameters) => Task.CompletedTask;
                protected virtual void BuildRenderTree(RenderTreeBuilder builder) { }
                protected virtual void OnInitialized() { }
                protected virtual Task OnInitializedAsync() => Task.CompletedTask;
                protected virtual void OnParametersSet() { }
                protected virtual bool ShouldRender() => true;
                protected virtual void OnAfterRender(bool firstRender) { }
                protected virtual Task OnAfterRenderAsync(bool firstRender) => Task.CompletedTask;
                protected void StateHasChanged() { }
                protected Task InvokeAsync(Action work) => Task.CompletedTask;
                protected Task InvokeAsync(Func<Task> work) => Task.CompletedTask;
            }
        }
        """;
}
