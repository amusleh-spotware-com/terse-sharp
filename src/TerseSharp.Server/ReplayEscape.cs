namespace TerseSharp.Server;

internal static class ReplayEscape
{
    public static string For(string tool) => tool switch
    {
        "load_workspace" => "reload=true",
        "analyze" or "get_diagnostics" => "a changed argument such as maxResults=",
        "gate" => "a changed argument such as verbose=",
        _ => "a changed argument",
    };
}
