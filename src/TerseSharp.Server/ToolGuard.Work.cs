namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] Supporting =
    [
        "export", "set", "unset", "shopt", "alias", "declare", "typeset", "local", "readonly", "source", ".", "trap", "wait", "return", "foreach",
        "set-variable", "new-variable", "set-item", "write-output", "write-host", "less", "more",
        "select-object", "sort-object", "measure-object", "where-object", "format-table", "format-list", "out-string", "out-null",
    ];

    private static bool IsWork(Stage[] stages, int index, int depth = 0)
    {
        var text = Statement(stages[index].Text);
        var command = Tokenized(Substituted(text));

        if (Supports(command) || Idles(text))
            return false;

        if (Unwrapped(text) is { } inside)
            return depth < MaxNesting && WorksInside(Stages(Sheltered(inside.Text)), depth + 1);

        return !Attends(stages[index], text) && !Follows(stages, index, command);
    }

    private static bool WorksInside(Stage[] inner, int depth) =>
        inner.Index().Any(entry => !OnlyReads(entry.Item.Text) && IsWork(inner, entry.Index, depth));

    private static bool OnlyReads(string text) =>
        IsTextRead(text) || (Command(text) is ["git", ..] command && Scan(command, 1, GitGlobals) is "status" or "log" or "diff" or "show" or "ls-files");

    private static bool LeavesWork(string rest)
    {
        var kept = Stages(rest);

        return kept.Index().Any(entry => IsWork(kept, entry.Index));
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
}
