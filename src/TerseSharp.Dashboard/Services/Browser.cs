using Microsoft.JSInterop;

namespace TerseSharp.Dashboard.Services;

public sealed class Browser(IJSRuntime script)
{
    public Task<string> TokenAsync(CancellationToken cancellationToken) => AskAsync("terse.token", cancellationToken);

    public Task<string> ThemeAsync(CancellationToken cancellationToken) => AskAsync("terse.theme", cancellationToken);

    public Task<string> SwitchThemeAsync(CancellationToken cancellationToken) => AskAsync("terse.switchTheme", cancellationToken);

    public async Task<bool> CopyAsync(string text, CancellationToken cancellationToken)
    {
        try
        {
            await script.InvokeVoidAsync("terse.copy", cancellationToken, text);

            return true;
        }
        catch (JSException)
        {
            return false;
        }
    }

    private async Task<string> AskAsync(string function, CancellationToken cancellationToken)
    {
        try
        {
            return await script.InvokeAsync<string>(function, cancellationToken);
        }
        catch (JSException)
        {
            return string.Empty;
        }
    }
}
