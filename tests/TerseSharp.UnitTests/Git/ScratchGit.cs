using TerseSharp.Server;

namespace TerseSharp.UnitTests.Git;

public sealed class ScratchGit : IDisposable
{
    private static readonly DateTime LongAgo = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-git-");

    public string Root => Directory.CreateDirectory(Path.Combine(directory.FullName, "main")).FullName;

    public string Beside(string name) => Path.Combine(directory.FullName, name);

    public async Task StartedAsync()
    {
        await RunAsync("init", "--quiet", "--initial-branch=main");
        await RunAsync("config", "user.name", "terse");
        await RunAsync("config", "user.email", "terse@example.invalid");
        await RunAsync("config", "commit.gpgsign", "false");
        await RunAsync("config", "core.autocrlf", "false");
        await CommittedAsync("one");
        await CommittedAsync("two");
    }

    public Task WrittenAsync(string name, string text) => File.WriteAllTextAsync(Path.Combine(Root, name), text, TestContext.Current.CancellationToken);

    public async Task CommittedAsync(string text)
    {
        await WrittenAsync("notes.md", text + "\n");
        await RunAsync("add", "--all");
        await RunAsync("commit", "--quiet", "-m", text);
    }

    public Task<string> RunAsync(params string[] arguments) => RunInAsync(Root, arguments);

    public static async Task<string> RunInAsync(string folder, params string[] arguments)
    {
        var run = await GitRunner.ReadAsync(folder, arguments, TestContext.Current.CancellationToken);

        Assert.True(run.IsOk, run.Error?.Message);

        return run.Value ?? string.Empty;
    }

    public void Aged()
    {
        foreach (var entry in new DirectoryInfo(directory.FullName).EnumerateFileSystemInfos("*", SearchOption.AllDirectories).Where(static entry => entry.LastWriteTimeUtc > LongAgo))
        {
            entry.Attributes &= ~FileAttributes.ReadOnly;
            entry.LastWriteTimeUtc = LongAgo;
        }
    }

    public void Dispose()
    {
        for (var attempt = 0; attempt < 20 && !IsDeleted(); attempt++)
            SpinWait.SpinUntil(static () => false, 100);
    }

    private bool IsDeleted()
    {
        try
        {
            foreach (var file in directory.EnumerateFiles("*", SearchOption.AllDirectories))
                file.Attributes = FileAttributes.Normal;

            directory.Delete(recursive: true);

            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }
}
