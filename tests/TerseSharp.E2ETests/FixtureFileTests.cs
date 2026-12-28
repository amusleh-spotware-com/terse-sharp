namespace TerseSharp.E2ETests;

public sealed class FixtureFileTests
{
    [Fact]
    public async Task RestoreAsync_WhileAnotherHandleHoldsTheFile_RetriesAndPutsBackTheTextAndItsTimestamp()
    {
        var path = Path.Combine(Path.GetTempPath(), "terse-restore-" + Guid.NewGuid().ToString("N") + ".txt");
        var stamp = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

        await File.WriteAllTextAsync(path, "mutated", TestContext.Current.CancellationToken);

        try
        {
            Task restoring;

            await using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                restoring = FixtureFile.RestoreAsync(path, "original", stamp);

                Assert.False(restoring.IsCompleted);
            }

            await restoring;

            Assert.Equal("original", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken));
            Assert.Equal(stamp, File.GetLastWriteTimeUtc(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
