using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TerseSharp.Server.Dashboard;

internal static class EventLog
{
    public const string Pattern = "*.jsonl";
    public const string BlockWriter = "guard";

    private const int Attempts = 50;

    private static readonly JsonWriterOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(10);
    private static readonly FileShare Alone = OperatingSystem.IsWindows() ? FileShare.Read : FileShare.None;

    public static string Folder(string home, string repository) => Path.Join(DashboardFolder.Events(home), RepositoryIdentity.Key(repository));

    public static async Task KeepAsync(string home, UsageEvent entry, string writer, CancellationToken cancellationToken)
    {
        if (!await AppendAsync(home, entry, writer, cancellationToken).ConfigureAwait(false))
            await Console.Error.WriteLineAsync("terse dashboard event not recorded: its file stayed in use".AsMemory(), cancellationToken).ConfigureAwait(false);
    }

    public static async Task<bool> AppendAsync(string home, UsageEvent entry, string writer, CancellationToken cancellationToken)
    {
        var folder = Folder(home, entry.Repository);
        var path = Path.Join(folder, string.Create(CultureInfo.InvariantCulture, $"{entry.At.UtcDateTime:yyyyMMddHH}-{writer}.jsonl"));
        var line = Line(entry);

        DashboardFolder.Created(folder);

        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            if (await WrittenAsync(path, line, cancellationToken).ConfigureAwait(false))
                return true;

            await Task.Delay(Pause, cancellationToken).ConfigureAwait(false);
        }

        return false;
    }

    private static ReadOnlyMemory<byte> Line(UsageEvent entry)
    {
        var buffer = new ArrayBufferWriter<byte>();

        using (var writer = new Utf8JsonWriter(buffer, Plain))
            JsonSerializer.Serialize(writer, entry, UsageJson.Default.UsageEvent);

        buffer.Write("\n"u8);

        return buffer.WrittenMemory;
    }

    private static async Task<bool> WrittenAsync(string path, ReadOnlyMemory<byte> line, CancellationToken cancellationToken)
    {
        try
        {
            var stream = new FileStream(path, FileMode.Append, FileAccess.Write, Alone, bufferSize: 1, FileOptions.Asynchronous);

            await using (stream.ConfigureAwait(false))
                await stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);

            return true;
        }
        catch (IOException exception) when (exception is not (DirectoryNotFoundException or PathTooLongException))
        {
            return false;
        }
    }
}
