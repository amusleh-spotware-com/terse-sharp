namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private const string FunctionBody = ") {";

    private static readonly char[] Grouping = ['(', ')', '{', '}', ' ', '\t', '\r', '\n'];

    private static string Statement(string stage)
    {
        var text = Unkeyworded(stage.Trim(Grouping)).Trim(Grouping);
        var body = text.LastIndexOf(FunctionBody, StringComparison.Ordinal);

        return body < 0 ? text : text[(body + FunctionBody.Length)..].Trim(Grouping);
    }

    private static bool Follows(Stage[] stages, int index, string[] command) =>
        index > 0 && (stages[index - 1].Text is [.., '\\'] || Terminates(stages[..index], command));

    private static bool Terminates(Stage[] earlier, string[] command) =>
        command is [var word] && Array.Exists(earlier, stage => stage.Text.Contains("<<", StringComparison.Ordinal) && Mentions(stage.Text, word));
}
