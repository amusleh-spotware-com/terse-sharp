namespace TerseSharp.Core;

public readonly record struct SourceFormat(bool Verbose, bool Comments);

public readonly record struct SourceAnswer(string Text, string Trailer);

public sealed class SourceBatch(IReadOnlyList<string> symbolIds, SourceFormat format)
{
    public const int MaxSymbols = 20;

    private const string Tool = "get_symbol_source";

    public async Task<SourceAnswer> AnsweredAsync(Func<string, ResponseBuilder, Task<bool>> append, string arguments)
    {
        var response = new ResponseBuilder(Tool, string.Join(", ", symbolIds)).Verbose(format.Verbose);
        var taken = Math.Min(symbolIds.Count, MaxSymbols);
        var progress = new Progress(0, 0, 0);

        while (progress.Reached < taken
            && await PartAsync(append, symbolIds[progress.Reached]).ConfigureAwait(false) is var part
            && progress.Fits(part))
        {
            response.Note(part.Text);
            progress = progress.With(part);
        }

        return new(
            response.Answered(progress.Answered, progress.Reached, "symbols").ToString(),
            Trailer(progress.Reached, taken, arguments));
    }

    private static async Task<Part> PartAsync(Func<string, ResponseBuilder, Task<bool>> append, string symbolId)
    {
        var response = new ResponseBuilder(Tool, symbolId);
        var resolved = await append(symbolId, response).ConfigureAwait(false);

        return new(response.ToString(), resolved);
    }

    private string Trailer(int reached, int taken, string arguments)
    {
        if (reached == symbolIds.Count)
            return string.Empty;

        var bound = reached < taken
            ? string.Create(CultureInfo.InvariantCulture, $" before the {FileService.MaxResponseCharacters}-character ceiling")
            : string.Create(CultureInfo.InvariantCulture, $", {reached} per call");

        return string.Create(
            CultureInfo.InvariantCulture,
            $"\nPARTIAL {reached} of {symbolIds.Count} symbolIds answered{bound} - the rest, with this call's other arguments:\n{ResponseBuilder.Next(Tool, "symbolIds", [.. symbolIds.Skip(reached)])}{arguments}");
    }

    private readonly record struct Part(string Text, bool Resolved);

    private readonly record struct Progress(int Answered, int Reached, int Characters)
    {
        public bool Fits(Part part) => Reached is 0 || Characters + part.Text.Length < FileService.MaxResponseCharacters;

        public Progress With(Part part) => new(Answered + (part.Resolved ? 1 : 0), Reached + 1, Characters + part.Text.Length + 1);
    }
}
