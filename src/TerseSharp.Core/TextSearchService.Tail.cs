namespace TerseSharp.Core;

public static partial class TextSearchService
{
    private static void SingleFileTail(ResponseBuilder response, List<string> records, SearchTally tally)
    {
        if (tally.Files != 1 || tally.Shown >= tally.Total || ArgumentLine.SinglePath(records) is not { } only)
            return;

        response.Note(string.Create(CultureInfo.InvariantCulture, $"every match is in ONE file, so a narrower glob= cannot help - its newest lines are read_text path=\"{only}\" tail=N, and unique=true folds repeated lines"));
    }
}
