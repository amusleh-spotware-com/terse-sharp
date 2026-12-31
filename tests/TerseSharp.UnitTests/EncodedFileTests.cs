using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class EncodedFileTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("terse-encoded-");

    public void Dispose() => directory.Delete(recursive: true);

    [Fact]
    public async Task TextAsync_WhileAnotherProgramWritesTheFile_FailsInsteadOfReadingHalfOfIt()
    {
        if (!OperatingSystem.IsWindows())
            Assert.Skip("only Windows keeps a file from its readers");

        var path = Path.Combine(directory.FullName, "half.json");

        await using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 0, FileOptions.Asynchronous))
        {
            await writer.WriteAsync("{ \"half\""u8.ToArray(), TestContext.Current.CancellationToken);

            await Assert.ThrowsAnyAsync<IOException>(() => EncodedFile.TextAsync(path, TestContext.Current.CancellationToken));

            await writer.WriteAsync(": 1 }"u8.ToArray(), TestContext.Current.CancellationToken);
        }

        Assert.Equal("{ \"half\": 1 }", await EncodedFile.TextAsync(path, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4096)]
    [InlineData(1_000_003)]
    public async Task TextAsync_ForAFileOfAnySize_ReadsAllOfIt(int length)
    {
        var path = Path.Combine(directory.FullName, "whole.txt");
        var text = new string('x', length);

        await File.WriteAllTextAsync(path, text, TestContext.Current.CancellationToken);

        Assert.Equal(text, await EncodedFile.TextAsync(path, TestContext.Current.CancellationToken));
    }
}
