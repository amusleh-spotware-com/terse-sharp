namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static bool Lossy(Judgement entry) =>
        entry.Pipeline.Text.Contains("<<", StringComparison.Ordinal) || Array.Exists(Stages(entry.Pipeline.Text), Acts);

    private static bool Acts(Stage stage) =>
        stage.Fed && Command(stage.Text) is [var driver, .. var arguments] && Changes(Driver(driver), Unredirected(arguments));

    private static bool Changes(string driver, string[] arguments) => driver switch
    {
        "sh" or "bash" or "git" or "patch" => true,
        "tee" => Array.Exists(arguments, static argument => !argument.StartsWith('-')),
        "sed" or "sort" or "uniq" or "iconv" or "dos2unix" or "unix2dos" => !WritesOnlyStdout(driver, arguments),
        _ => false,
    };

    private static string[] Unredirected(string[] arguments)
    {
        var redirect = Array.FindIndex(arguments, static argument => RedirectOperatorLength(argument) > 0);

        return redirect < 0 ? arguments : arguments[..redirect];
    }
}
