namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static readonly string[] StdinReaders = ["head", "tail", "grep", "wc", "cat", "nl"];

    private static Pipeline? Entering(Pipeline pipeline, Stage[] stages) => stages switch
    {
        [_] => pipeline,
        [var cd, { Fed: false } fallback] when Exits(fallback.Text) && Ored(pipeline.Text) => pipeline with { Text = cd.Text },
        _ => null,
    };

    private static bool Exits(string stage) => Tokenized(stage) is ["exit" or "return"] or ["exit" or "return", _];

    private static bool Ored(string pipeline) => Masked(pipeline).Contains("||", StringComparison.Ordinal);

    private static ReadOnlySpan<char> Destination(ReadOnlySpan<char> operand)
    {
        var rest = Optionless(operand.Trim());

        for (var index = 0; index < rest.Length; index++)
        {
            if ((index is 0 || rest[index - 1] is ' ' or '\t') && RedirectOperatorLength(rest[index..]) > 0)
                return rest[..index].TrimEnd();
        }

        return rest;
    }

    private static ReadOnlySpan<char> Optionless(ReadOnlySpan<char> operand)
    {
        var rest = operand;

        while (rest is ['-', '-' or 'L' or 'P', ' ' or '\t', ..])
            rest = rest[3..].TrimStart();

        return rest;
    }

    private static bool AndedOrPiped(string command)
    {
        var masked = Masked(command).Replace("&&", "  ", StringComparison.Ordinal);

        return masked.AsSpan().IndexOfAny("&;\n") < 0 && !masked.Contains("||", StringComparison.Ordinal);
    }

    private static bool Drained(string pipeline)
    {
        var stages = Stages(pipeline);

        for (var index = 1; index < stages.Length; index++)
        {
            if (!stages[index].Fed || !Filters(stages[index].Text))
                return false;
        }

        return ReadOnly(pipeline);
    }

    private static bool[] Opaque(Stage[] stages, bool[] bodies)
    {
        for (var index = 0; index < stages.Length; index++)
        {
            if (!bodies[index] && stages[index].Text.Contains("<<", StringComparison.Ordinal) && !GitFed(stages[index].Text))
                return new bool[stages.Length];
        }

        return bodies;
    }

    private static bool GitFed(string stage) =>
        Command(stage) is [var driver, ..] && Driver(driver) is "git" && !stage.Contains('>', StringComparison.Ordinal);

    private static bool Filters(string stage) => IsStdoutFilter(stage) || StdinRead(stage);

    private static bool StdinRead(string stage) =>
        Command(stage) is [var driver, ..] && StdinReaders.Contains(Driver(driver), StringComparer.Ordinal) && ReadsStdin(stage);
}
