using ModelContextProtocol.Server;

namespace TerseSharp.Server.Tools;

public sealed partial class XamlTools
{
    [McpServerTool(Name = "xaml_find", ReadOnly = true)]
    [Description("Find XAML elements across the workspace by element type, x:Name, resource key, x:Uid or binding text. Use instead of Grep over .xaml files.")]
    public Task<string> XamlFind(
        [Description("Value to look for.")] string query,
        [Description("What to match: type (default), name, resource, uid or binding.")] string? kind = null,
        [Description("Workspace or worktree name.")] string? workspace = null,
        [Description("Max results (100).")] int maxResults = 0,
        [Description("Scope: file, dir or glob.")] string? path = null) =>
        context.WithWorkspace(workspace, path, loaded =>
            NavigationTools.Unwrap(XamlService.Find(loaded, query, kind ?? "type", NavigationTools.Cap(maxResults, 100), path)));
}
