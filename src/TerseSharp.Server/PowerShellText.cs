using System.Text.RegularExpressions;

namespace TerseSharp.Server;

internal static class PowerShellText
{
    public static List<string> Statements(string command)
    {
        List<string> statements = [];
        var cursor = default(PowerShellCursor);
        var start = 0;

        for (var index = 0; index < command.Length; index++)
        {
            cursor = cursor.After(command[index]);

            if (!cursor.EndsStatement(command, index))
                continue;

            statements.Add(command[start..index].Trim());
            start = index + 1;
        }

        statements.Add(command[start..].Trim());
        statements.RemoveAll(static statement => statement.Length is 0);

        return statements;
    }
}

internal readonly record struct PowerShellCursor(char Quote, int Depth)
{
    public PowerShellCursor After(char current)
    {
        var quote = (Quote, current) switch
        {
            ('\0', '"' or '\'') => current,
            _ when Quote == current => '\0',
            _ => Quote,
        };

        return new(quote, quote is '\0' ? Math.Max(0, Depth + Nesting(current)) : Depth);
    }

    public bool EndsStatement(string command, int index) => this is { Quote: '\0', Depth: 0 } && command[index] switch
    {
        ';' => true,
        '\n' => command.AsSpan(0, index).TrimEnd() is not [.., '|' or ',' or '+' or '='],
        _ => false,
    };

    private static int Nesting(char current) => current switch
    {
        '(' or '{' or '[' => 1,
        ')' or '}' or ']' => -1,
        _ => 0,
    };
}

internal static partial class PowerShellVariables
{
    public static string Bound(string command)
    {
        Dictionary<string, string> values = [with(StringComparer.OrdinalIgnoreCase)];

        if (VariableCmdlet().IsMatch(command))
            return command;

        foreach (var statement in PowerShellText.Statements(command))
        {
            if (Assignment().Match(statement) is { Success: true } assigned && Bindings(command, assigned.Groups["name"].Value) is 1)
                Remember(values, assigned);
        }

        return values.Count is 0 ? command : Filled(command, values);
    }

    private static void Remember(Dictionary<string, string> values, Match assigned)
    {
        var text = assigned.Groups["expandable"] is { Success: true } expandable ? Expanded(expandable.Value, values) : assigned.Groups["literal"].Value;

        if (text.Length > 0 && !Unknown().IsMatch(text))
            values[assigned.Groups["name"].Value] = Slashed(text, text);
    }

    private static int Bindings(string command, string name) => Regex.Count(
        command,
        @"\$\{?(?:\w+:)?" + name + @"\}?\s*(?:[-+*/%?]{0,2}=(?!=)|,|\+\+|--)|foreach\s*\(\s*\$\{?" + name + @"\b|-(?:\w+Variable|ov|ev|wv|iv|pv)\s+[""'+]*" + name + @"\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string Filled(string command, Dictionary<string, string> values) => Word().Replace(command, word => word switch
    {
        _ when word.Groups["inner"].Success => "\"" + Expanded(word.Groups["inner"].Value, values) + "\"",
        _ when word.Groups["name"].Success => Spaced(Placed(word, values)),
        _ => word.Value,
    });

    private static string Expanded(string text, Dictionary<string, string> values) => Reference().Replace(text, reference => Placed(reference, values));

    private static string Placed(Match reference, Dictionary<string, string> values) =>
        values.TryGetValue(reference.Groups["name"].Value, out var value) ? value + Slashed(reference.Groups["tail"].Value, value) : reference.Value;

    private static string Spaced(string text) => text.AsSpan().ContainsAnyWhiteSpace() ? "'" + text + "'" : text;

    private static string Slashed(string text, string anchor) => Path.IsPathRooted(anchor) ? text.Replace('\\', '/') : text;

    [GeneratedRegex("""^\$(?<name>\w+)\s*=\s*(?:'(?<literal>[^'"\r\n]*)'|"(?<expandable>[^"'\r\n]*)")$""")]
    private static partial Regex Assignment();

    [GeneratedRegex("""'[^']*'|"(?<inner>[^"]*)"|\$\{?(?<name>\w+)\}?(?![\w:])(?!\s*=[^=])(?<tail>[^\s"';|),$]*)""")]
    private static partial Regex Word();

    [GeneratedRegex("""\$\{?(?<name>\w+)\}?(?![\w:])(?<tail>[^\s"';|),$]*)""")]
    private static partial Regex Reference();

    [GeneratedRegex(@"(?<![\w-])(?:(?:Set|New|Clear|Remove)-Variable|set|si|sv|nv|clv|rv)(?![\w-])|\bvariable:", RegexOptions.IgnoreCase)]
    private static partial Regex VariableCmdlet();

    [GeneratedRegex(@"\$(?!env:)", RegexOptions.IgnoreCase)]
    private static partial Regex Unknown();
}
