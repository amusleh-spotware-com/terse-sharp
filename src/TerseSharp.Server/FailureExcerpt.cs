using System.Text;

namespace TerseSharp.Server;

internal sealed class FailureExcerpt
{
    private const int MaxLines = 30;
    private const int LineHead = 1200;
    private const int LineTail = 400;
    private const int MaxMessage = 4000;
    private const int MaxAnswer = 24000;
    private const string Withheld = "(message withheld, the answer is at its size limit)";
    private const string FolderName = "terse-failures";

    private static readonly TimeSpan Retention = TimeSpan.FromDays(2);

    private int remaining = MaxAnswer;

    public bool Clipped { get; private set; }

    public List<string> Lines(string message)
    {
        var budget = Math.Min(MaxMessage, remaining);
        List<string> kept = [];

        foreach (var line in message.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (kept.Count == MaxLines || budget <= 0)
            {
                Clipped = true;
                break;
            }

            kept.Add(Shortened(line));
            budget -= kept[^1].Length;
            remaining -= kept[^1].Length;
        }

        return kept is [] && message.Length > 0 ? [Withheld] : kept;
    }

    public static async Task<string?> SavedAsync(IReadOnlyList<TestFailure> failures, int shown, CancellationToken cancellationToken)
    {
        var excerpt = new FailureExcerpt();

        foreach (var failure in failures.Take(shown))
            excerpt.Lines(failure.Message);

        return excerpt.Clipped || failures.Count > shown ? await WrittenAsync(failures, cancellationToken).ConfigureAwait(false) : null;
    }

    private string Shortened(string line)
    {
        if (line.Length <= LineHead + LineTail)
            return line;

        Clipped = true;

        return string.Create(CultureInfo.InvariantCulture, $"{line.AsSpan(0, LineHead)} ...({line.Length - LineHead - LineTail} characters cut)... {line.AsSpan(line.Length - LineTail)}");
    }

    private static async Task<string?> WrittenAsync(IReadOnlyList<TestFailure> failures, CancellationToken cancellationToken)
    {
        try
        {
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), FolderName));
            var path = Path.Combine(folder.FullName, Guid.CreateVersion7().ToString("N") + ".txt");
            var text = new StringBuilder();

            foreach (var failure in failures)
                text.Append("FAIL ").AppendLine(failure.Name).AppendLine(failure.Message).AppendLine(failure.Frame).AppendLine();

            Prune(folder);
            await File.WriteAllTextAsync(path, text.ToString(), cancellationToken).ConfigureAwait(false);

            return path;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void Prune(DirectoryInfo folder)
    {
        foreach (var stale in folder.EnumerateFiles("*.txt").Where(static file => DateTime.UtcNow - file.LastWriteTimeUtc > Retention))
            stale.Delete();
    }
}
