namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static string Rerouted(Batch batch, string command)
    {
        var units = Units(batch);
        var parts = Grouped(Remaining(batch.Stages, batch.Placed, batch.Replaced), batch.Placed, batch.Text).ConvertAll(entry => batch.Text[entry.Span].Trim());
        var joint = Joining(command, batch.Replaced) with { Entangled = Entangled(batch), Asked = Array.Exists(Conditional(batch), Tests) };

        return Reissue(batch.Verdicts, units, parts, joint);
    }

    private static bool Entangled(Batch batch)
    {
        var cut = Blocks(batch.Placed, batch.Text).FindAll(block => Cut(batch, block));

        for (var index = 0; index < batch.Stages.Length; index++)
        {
            if (Left(batch, index) && cut.Exists(block => Within(batch.Placed[index].Span, block)))
                return true;
        }

        return false;
    }

    private static bool Cut(Batch batch, Range block)
    {
        for (var index = 0; index < batch.Placed.Length; index++)
        {
            if (batch.Replaced[index] && Within(batch.Placed[index].Span, block))
                return true;
        }

        return false;
    }

    private static bool Left(Batch batch, int index) =>
        !batch.Replaced[index] && !batch.Placed[index].Body && Works(Unkeyworded(batch.Stages[index].Text));

    private static bool Works(string statement) => !Framing(statement) && FirstWord(statement) is not
        ([] or "for" or "select" or "do" or "done" or "then" or "else" or "fi" or "{" or "}" or "(" or ")"
            or "[" or "[[" or "test" or "read" or "false" or "break" or "continue");

    private static string[] Conditional(Batch batch) =>
        [.. batch.Stages.Where((_, index) => batch.Verdicts[index].Denied).Select(static stage => stage.Text)];

    private static bool Tests(string statement) =>
        Tokenized(statement).TakeWhile(static word => Leads(word)).Any(static word => word is "if" or "elif" or "while" or "until");

    private static string Conditions(Joint joint) => joint switch
    {
        { Asked: true } => ", and keep the if, while or until condition on it",
        { Gated: true } => ", and keep each && and || condition on it",
        _ => string.Empty,
    };
}
