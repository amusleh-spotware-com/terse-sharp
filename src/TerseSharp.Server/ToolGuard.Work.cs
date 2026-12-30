namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string FunctionBody = ") {";

    private static readonly char[] Grouping = ['(', ')', '{', '}', ' ', '\t', '\r', '\n'];

    private static readonly string[] Supporting =
    [
        "export", "set", "unset", "shopt", "alias", "declare", "typeset", "local", "readonly", "source", ".", "trap", "wait", "return", "foreach",
        "set-variable", "new-variable", "set-item", "write-output", "write-host", "less", "more",
        "select-object", "sort-object", "measure-object", "where-object", "format-table", "format-list", "out-string", "out-null",
    ];

    private static bool IsWork(Stage[] stages, int index)
    {
        var text = Statement(stages[index].Text);
        var command = Tokenized(Substituted(text));

        if (Supports(command) || Idles(text))
            return false;

        return !Attends(stages[index], text) && !Follows(stages, index, command);
    }

    private static bool LeavesWork(string rest)
    {
        Stage[] kept = [.. Stages(rest)];

        return Enumerable.Range(0, kept.Length).Any(index => IsWork(kept, index));
    }

    private static string Statement(string stage)
    {
        var text = Unkeyworded(stage.Trim(Grouping)).Trim(Grouping);
        var body = text.LastIndexOf(FunctionBody, StringComparison.Ordinal);

        return body < 0 ? text : text[(body + FunctionBody.Length)..].Trim(Grouping);
    }

    private static bool Supports(string[] command) => command switch
    {
        [] or [['#', ..], ..] or [['$', ..], "=", ..] => true,
        [var program, ..] => Supporting.Contains(program, StringComparer.OrdinalIgnoreCase),
    };

    private static bool Idles(string text) => Shifts(text) || IsSleepCall(text) || !Works(text);

    private static bool Attends(Stage stage, string text) => OnlyPrints(stage) || ReadsNothing(text) || FeedsShell(text);

    private static bool OnlyPrints(Stage stage) => stage.Fed && !Acts(stage);

    private static bool ReadsNothing(string text) => IsTextRead(text) && PathOperands(text).Count is 0;

    private static bool FeedsShell(string text) => text.Contains("<<", StringComparison.Ordinal) && Shelled(text);

    private static bool Follows(Stage[] stages, int index, string[] command) =>
        index > 0 && (stages[index - 1].Text is [.., '\\'] || Terminates(stages[..index], command));

    private static bool Terminates(Stage[] earlier, string[] command) =>
        command is [var word] && Array.Exists(earlier, stage => stage.Text.Contains("<<", StringComparison.Ordinal) && Mentions(stage.Text, word));
}
