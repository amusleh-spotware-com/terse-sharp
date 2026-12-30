using System.Text.RegularExpressions;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] Viewers = ["jq", "column", "tac", "rev", "fold"];
    private static readonly string[] AwkReaches = [">", QuotedGreater.ToString(), "|", "system", "getline"];

    private static bool Lossy(Judgement entry) =>
        entry.Pipeline.Text.Contains("<<", StringComparison.Ordinal) || Array.Exists(Stages(entry.Pipeline.Text), Acts);

    private static bool Acts(Stage stage) => stage.Fed && !Prints(WithoutRedirects(stage.Text));

    private static bool Prints(string stage) => Filters(stage) || Command(stage) switch
    {
        ["awk", .. var arguments] => Reports(arguments),
        [var driver, ..] => Viewers.Contains(driver, StringComparer.Ordinal),
        _ => false,
    };

    private static bool Reports(string[] arguments) =>
        !Array.Exists(arguments, static argument => argument is ['-', 'f' or 'i' or '-' or 'e', ..] || Array.Exists(AwkReaches, reach => argument.Contains(reach, StringComparison.Ordinal)));

    private static string WithoutRedirects(string stage) => PlainRedirect().Replace(stage, string.Empty);

    [GeneratedRegex(@"(?<=\s)(?:\d*|&)(?:>>|>[|\uE004\uE005]|>)\s*[^\s(]\S*")]
    private static partial Regex PlainRedirect();
}
