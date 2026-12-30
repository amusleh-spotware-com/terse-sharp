using System.Buffers;
using System.Text.RegularExpressions;

namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const int MaxHead = 60;

    private static readonly SearchValues<string> PowerShellOpaque = SearchValues.Create(["@'", "@\"", "<#"], StringComparison.Ordinal);

    private static GuardVerdict OnPowerShell(string? command, string? cwd)
    {
        if (command is null || command.AsSpan().ContainsAny(PowerShellOpaque))
            return Allowed;

        var translated = Bashed(command);
        var verdict = OnBash(translated, cwd);

        return verdict switch
        {
            { Denied: false } => verdict,
            { Rewrite: { } rest, Weight: not GuardWeight.Firm } when LeavesWork(rest) => Advising([verdict]),
            _ => InPowerShell(verdict, command, translated, cwd),
        };
    }

    private static GuardVerdict InPowerShell(GuardVerdict whole, string command, string translated, string? cwd)
    {
        var parts = PowerShellText.Statements(translated);
        var verdicts = EachStatement(parts, command, cwd);
        var written = PowerShellText.Statements(command);
        var spoken = (verdicts.FindIndex(static verdict => verdict.Denied), parts.Count) switch
        {
            ( < 0, _) => IsNap(whole) ? PowerShellNap(command) : Spoken(whole with { Rewrite = null }),
            (var first, 1) => Spoken(verdicts[first]),
            (var first, _) => Batched(verdicts, written.Count == parts.Count ? written : parts, first),
        };

        return spoken with { Nap = whole.Nap is null ? null : PowerShellSleepReason };
    }

    private static List<GuardVerdict> EachStatement(List<string> parts, string command, string? cwd)
    {
        var place = new StageDirectory(cwd, false);
        List<Part> placed = [with(parts.Count)];

        foreach (var part in parts)
        {
            placed.Add(new(Sheltered(part), place));
            place = Moving(placed[^1].Text) ? Entered(placed[^1].Text, place, cwd) : place;
        }

        return [.. Assessed([.. placed], string.Empty, cwd).Index().Select(entry => Uttered(entry.Item.Settled, placed[entry.Index].Text, command))];
    }

    private static GuardVerdict Uttered(GuardVerdict judged, string text, string command) => (judged.Denied, Sleeping(text)) switch
    {
        (true, _) => Unsheltered(judged),
        (_, true) => PowerShellNap(command),
        _ => judged,
    };

    private static GuardVerdict Batched(List<GuardVerdict> verdicts, List<string> shown, int first)
    {
        var calls = verdicts.Where(static verdict => verdict.Denied).Select(static verdict => verdict.Routing).OfType<string>().Distinct(StringComparer.Ordinal);
        var rest = string.Join(", ", shown.Index().Where(entry => !verdicts[entry.Index].Denied).Select(static entry => Head(entry.Index, entry.Item)));
        var denied = Spoken(verdicts[first]);
        var unchanged = rest.Length is 0 ? string.Empty : " Not replaced - run these unchanged, as ONE PowerShell call: " + rest;

        return denied with
        {
            Routing = string.Join("  then  ", calls),
            Reason = string.Create(CultureInfo.InvariantCulture, $"TerseSharp guard: NOTHING in this PowerShell batch ran, because of statement {first + 1}. {denied.Reason}{unchanged}"),
        };
    }

    private static string Head(int index, string statement)
    {
        var end = statement.AsSpan().IndexOfAny('\r', '\n');
        var line = end < 0 ? statement : statement[..end];
        var shown = line.Length > MaxHead ? line[..MaxHead] : line;

        return string.Create(CultureInfo.InvariantCulture, $"{index + 1} ('{shown}{(shown.Length < statement.Length ? "..." : string.Empty)}')");
    }

    private static GuardVerdict Spoken(GuardVerdict verdict) => verdict with
    {
        Reason = verdict.Reason
            .Replace("guard: Bash on '", "guard: PowerShell on '", StringComparison.Ordinal)
            .Replace("this Bash command", "this PowerShell command", StringComparison.Ordinal)
            .Replace("do not run this in Bash again", "do not run this in PowerShell again", StringComparison.Ordinal),
        Routing = verdict.Routing?
            .Replace("re-issue each in Bash", "re-issue each in PowerShell", StringComparison.Ordinal)
            .Replace("re-issue the command in Bash", "re-issue the command in PowerShell", StringComparison.Ordinal),
    };

    private static string Bashed(string command)
    {
        var bound = PowerShellVariables.Bound(BacktickEscape().Replace(command, Unescaped));
        var patterned = PatternParameter().Replace(LocationCmdlet().Replace(bound, Relocated), Patterned);

        return QuotedDirectoryEnd().Replace(EnvironmentReference().Replace(PathParameter().Replace(patterned, " "), "$$$1"), "/");
    }

    private static string Patterned(Match match) => match.Groups[1].Success ? " -e '" + match.Groups[1].Value + "'" : " -e ";

    private static string Unescaped(Match match) => match.Groups[1].Success ? match.Groups[1].Value : " ";

    private static string Relocated(Match match) => match.Value.ToUpperInvariant() switch
    {
        "PUSH-LOCATION" or "PUSHD" => "pushd",
        "POP-LOCATION" or "POPD" => "popd",
        _ => "cd",
    };

    [GeneratedRegex(@"`(?:\r?\n|(.))")]
    private static partial Regex BacktickEscape();

    [GeneratedRegex(@"(?<=(?:^|[;|&{(\r\n])\s*)(?:Set-Location|sl|chdir|Push-Location|pushd|Pop-Location|popd)\b", RegexOptions.IgnoreCase)]
    private static partial Regex LocationCmdlet();

    [GeneratedRegex(@"\s-(?:Literal)?Path(?=\s)", RegexOptions.IgnoreCase)]
    private static partial Regex PathParameter();

    [GeneratedRegex("""\s-Pattern\s+(?:"([^"'$]*)"(?=\s|$|[;|)]))?""", RegexOptions.IgnoreCase)]
    private static partial Regex PatternParameter();

    [GeneratedRegex(@"\$env:(\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex EnvironmentReference();

    [GeneratedRegex("""\\(?=")""")]
    private static partial Regex QuotedDirectoryEnd();
}
