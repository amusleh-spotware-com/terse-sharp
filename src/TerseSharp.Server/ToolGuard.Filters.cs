using System.Text.RegularExpressions;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string SedAddress = """(?:\d+|\$|/(?:\\.|[^/\\\n])*/)""";
    private const string SedRange = "(?:" + SedAddress + "(?:,(?:" + SedAddress + "|[+~]\\d+))?)?!?";
    private const string SedPrint = SedRange + "[pdqP=]";
    private const string SedGroup = SedRange + @"\{\s*" + SedPrint + @"(?:\s*;\s*" + SedPrint + @")*\s*;?\s*(?:\}|$)";
    private const string SedSubstitute = """s(?<mark>[/|#,:])(?:\\.|(?!\k<mark>)[^\\\n])*\k<mark>(?:\\.|(?!\k<mark>)[^\\\n])*\k<mark>[gpIi0-9]*""";
    private const string SedCommand = "(?:" + SedPrint + "|" + SedGroup + "|" + SedSubstitute + ")";

    private static readonly string[] SedSwitches = ["-n", "-E", "-r", "-e", "-u", "-s", "-z", "-nE", "-En", "-nr", "-rn", "-ne", "--quiet", "--silent", "--regexp-extended"];

    private static bool WritesOnlyStdout(string driver, string[] arguments) => driver switch
    {
        "tr" => true,
        "sed" => Array.TrueForAll(arguments, PrintsOnly),
        "uniq" or "dos2unix" or "unix2dos" => Array.TrueForAll(arguments, static argument => argument is ['-', _, ..] || IsCount(argument)),
        "sort" or "cut" or "iconv" => !Array.Exists(arguments, NamesFile),
        _ => false,
    };

    private static bool PrintsOnly(string argument) =>
        argument.StartsWith('-') ? SedSwitches.Contains(argument, StringComparer.Ordinal) : PrintingScript().IsMatch(argument);

    private static bool NamesFile(string argument) =>
        argument.StartsWith('-') ? OutputsTree(argument) || argument.StartsWith("--o", StringComparison.Ordinal) : HasExtension(argument);

    [GeneratedRegex("^" + SedCommand + @"(?:\s*;\s*" + SedCommand + ")*$")]
    private static partial Regex PrintingScript();
}
