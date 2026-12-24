namespace TerseSharp.Server;

internal readonly record struct CallAnswer(string Text, CallTiming Timing);

internal readonly record struct CallStreams(TextWriter Output, TextWriter Timing, bool FailsOnError = false)
{
    public async Task<int> RefuseAsync(TerseError error, CancellationToken cancellationToken)
    {
        await Output.WriteLineAsync(error.Render().AsMemory(), cancellationToken).ConfigureAwait(false);

        return 1;
    }

    public async Task<int> AnswerAsync(CallAnswer answer, CancellationToken cancellationToken)
    {
        await Output.WriteLineAsync(answer.Text.AsMemory(), cancellationToken).ConfigureAwait(false);
        await Timing.WriteLineAsync(answer.Timing.ToString().AsMemory(), cancellationToken).ConfigureAwait(false);

        return FailsOnError && answer.Text.StartsWith("ERROR ", StringComparison.Ordinal) ? 1 : 0;
    }
}
