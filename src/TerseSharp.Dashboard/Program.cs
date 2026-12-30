using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using TerseSharp.Dashboard;
using TerseSharp.Dashboard.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<App>("#app");
builder.Services.AddSingleton(new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress), Timeout = TimeSpan.FromSeconds(40) });
builder.Services.AddSingleton<Browser>();
builder.Services.AddSingleton<ApiClient>();
builder.Services.AddSingleton<LiveState>();

await builder.Build().RunAsync();
