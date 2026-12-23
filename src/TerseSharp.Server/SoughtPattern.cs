using System.Buffers;
using System.Text.RegularExpressions;

namespace TerseSharp.Server;

internal readonly record struct SearchCall(string Tool, string Query);

internal readonly record struct SoughtCall(string Tool, string Argument);

internal readonly record struct SearchFlags(bool Basic, bool Fixed, bool Folded, bool Inverted, bool Word = false);

internal static partial class SoughtPattern
{
    private const string Literal = "search_text";
    private const string Expression = "search_regex";
    private const string Unknown = "<the literal>";
    private const string Folding = "(?i)";
    private const int MaxQuery = 400;

    private static readonly SearchValues<char> Operators = SearchValues.Create("\\.[]()*+?{}|^$");

    public static SoughtCall All(string?[] written, SearchFlags flags)
    {
        var calls = Array.ConvertAll(written, one => Of(one, flags));
        var tool = Array.Exists(calls, static call => call.Tool is Expression) ? Expression : Literal;

        return calls switch
        {
            _ when Array.Exists(calls, static call => call.Query is Unknown) => new(Literal, " query=\"" + Unknown + "\""),
            [var only] => new(tool, " query=\"" + only.Query + "\""),
            _ => new(tool, " queries=[" + string.Join(',', calls.Select(static call => "\"" + call.Query + "\"")) + "]"),
        };
    }

    public static SearchCall Of(string? written, SearchFlags flags)
    {
        if (written is not { Length: > 0 and <= MaxQuery } || flags.Inverted)
            return new(Literal, Unknown);

        var expression = flags.Basic ? BasicOperator().Replace(written, Extended) : written;
        var plain = flags.Fixed || !expression.AsSpan().ContainsAny(Operators);

        return (plain, flags) switch
        {
            (true, { Folded: false, Word: false }) => new(Literal, expression),
            _ => new(Expression, (flags.Folded ? Folding : string.Empty) + Bounded(flags.Fixed ? Regex.Escape(expression) : expression, flags.Word)),
        };
    }

    public static string? Unquoted(string word) => word switch
    {
        ['\'', .. var text, '\''] when !text.Contains('\'') => text.Replace("\"", ToolGuard.QuoteInCall, StringComparison.Ordinal),
        ['"', .. var text, '"'] when !text.Contains('"') && !ShellExpansion().IsMatch(text) => DoubleQuotedEscape().Replace(text, "$1"),
        _ when BareWord().IsMatch(word) => word,
        _ => null,
    };

    private static string Bounded(string expression, bool word) => word ? @"\b(?:" + expression + @")\b" : expression;

    private static string Extended(Match match) => match.ValueSpan switch
    {
        ['\\', '|' or '(' or ')' or '{' or '}' or '+' or '?'] => match.Value[1..],
        ['\\', ToolGuard.QuotedLess or ToolGuard.QuotedGreater] => @"\b",
        ['\\', ..] => match.Value,
        _ => "\\" + match.Value,
    };

    [GeneratedRegex(@"\\.|[|(){}+?]")]
    private static partial Regex BasicOperator();

    [GeneratedRegex(@"(?<!\\)\$[({_A-Za-z]|`")]
    private static partial Regex ShellExpansion();

    [GeneratedRegex(@"\\([\\$])")]
    private static partial Regex DoubleQuotedEscape();

    [GeneratedRegex("""^[^"'\\$`]+$""")]
    private static partial Regex BareWord();
}
