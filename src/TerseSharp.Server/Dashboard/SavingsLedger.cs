using System.Collections.Frozen;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TerseSharp.Server.Dashboard;

internal sealed partial class SavingsLedger
{
    private const string Clipped = "next: startLine=";
    private const string AnotherVersion = "ref";

    private static readonly FrozenSet<string> Shelled =
        FrozenSet.ToFrozenSet(["build", "run_tests", "rerun_failed", "list_tests"], StringComparer.Ordinal);

    private static readonly FrozenSet<string> ByArgument =
        FrozenSet.ToFrozenSet(["get_file_outline", "read_text", "xaml_outline", "xaml_codebehind", "razor_outline", "razor_codebehind", "resx_get"], StringComparer.Ordinal);

    private static readonly FrozenSet<string> ByAnswer =
        FrozenSet.ToFrozenSet(["get_symbol", "get_symbol_source"], StringComparer.Ordinal);

    private static readonly string[] Partial = ["startLine", "endLine", "lines", "ranges", "tail", "section", "select", "columns", "headings"];

    private readonly Lock gate = new();
    private readonly Dictionary<string, TextSize> left = [with(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase)];

    public static bool Measures(string tool) => Shelled.Contains(tool) || ByArgument.Contains(tool) || ByAnswer.Contains(tool);

    public static TextSize? Printed(string tool, TextSize? shown) => Shelled.Contains(tool) ? shown : null;

    public static int WholeFiles(string tool, IDictionary<string, JsonElement> arguments, string answer) =>
        Paths(tool, arguments, answer).Distinct(StringComparer.OrdinalIgnoreCase).Count() - (answer.Contains(Clipped, StringComparison.Ordinal) ? 1 : 0);

    public async Task<TextSize?> BaselineAsync(string tool, IDictionary<string, JsonElement> arguments, string answer, string root, CancellationToken cancellationToken)
    {
        FileInfo[] files = [.. Paths(tool, arguments, answer).Select(path => Existing(path, root)).OfType<FileInfo>().DistinctBy(static file => file.FullName)];

        if (files is [] || Passed(arguments, AnotherVersion))
            return null;

        var partial = Array.Exists(Partial, name => Passed(arguments, name)) || answer.Contains(Clipped, StringComparison.Ordinal);
        var sizes = await Task.WhenAll(files.Select(file => AvailableAsync(file, partial, cancellationToken))).ConfigureAwait(false);

        return Array.Exists(sizes, static size => size is null)
            ? null
            : Credited(files.Zip(sizes.OfType<TextSize>(), static (file, size) => KeyValuePair.Create(file.FullName, size)), partial ? TextSize.Of(answer) : TextSize.Unlimited);
    }

    private static IEnumerable<string> Paths(string tool, IDictionary<string, JsonElement> arguments, string answer) => tool switch
    {
        _ when ByArgument.Contains(tool) => Answered([.. Texts(arguments, "path"), .. Texts(arguments, "paths")], answer),
        _ when ByAnswer.Contains(tool) => Declaring().Matches(answer).Select(static match => match.Groups["path"].Value),
        _ => [],
    };

    private static IEnumerable<string> Answered(string[] requested, string answer) =>
        requested is [_, _, ..] ? requested.Where(path => HeadsAnEntry(path, answer)) : requested;

    private static bool HeadsAnEntry(string path, ReadOnlySpan<char> answer)
    {
        foreach (var line in answer.EnumerateLines())
        {
            if (line.SequenceEqual(path))
                return true;
        }

        return false;
    }

    private async Task<TextSize?> AvailableAsync(FileInfo file, bool partial, CancellationToken cancellationToken)
    {
        if (BuiltInRead.Refuses(file))
            return partial ? BuiltInRead.Page : null;

        return Left(file.FullName) ?? await BuiltInRead.WholeAsync(file, cancellationToken).ConfigureAwait(false);
    }

    private TextSize? Left(string path)
    {
        lock (gate)
            return left.TryGetValue(path, out var rest) ? rest : null;
    }

    private TextSize Credited(IEnumerable<KeyValuePair<string, TextSize>> files, TextSize most)
    {
        var credited = default(TextSize);

        lock (gate)
        {
            foreach (var (path, size) in files)
            {
                var available = left.GetValueOrDefault(path, size);
                var taken = available.AtMost(most - credited);

                left[path] = available - taken;
                credited += taken;
            }
        }

        return credited;
    }

    private static bool Passed(IDictionary<string, JsonElement> arguments, string name) =>
        arguments.TryGetValue(name, out var value) && value.ValueKind switch
        {
            JsonValueKind.False or JsonValueKind.Null => false,
            JsonValueKind.Number => value.GetDouble() is not 0,
            JsonValueKind.String => !value.ValueEquals(string.Empty),
            _ => true,
        };

    private static IEnumerable<string> Texts(IDictionary<string, JsonElement> arguments, string name) => arguments.TryGetValue(name, out var value)
        ? Texts(value)
        : [];

    private static IEnumerable<string> Texts(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => [value.GetString() ?? string.Empty],
        JsonValueKind.Array => value.EnumerateArray().SelectMany(Texts),
        _ => [],
    };

    private static FileInfo? Existing(string path, string root)
    {
        try
        {
            return path.Length > 0 && new FileInfo(Path.GetFullPath(path, root)) is { Exists: true } file ? file : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"^(?:at )?(?<path>(?:[A-Za-z]:)?[^:\r\n]+\.(?:cs|razor|cshtml|xaml|axaml)):\d", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Declaring();
}
