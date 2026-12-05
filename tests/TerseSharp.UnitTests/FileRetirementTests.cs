using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class FileRetirementTests
{
    [Fact]
    public async Task DeleteAsync_WhenTheFileIsBrieflyLocked_RetriesUntilTheDeleteLands()
    {
        var calls = 0;

        var failure = await FileRetirement.DeleteAsync("Locked.cs", _ => LockedFor(2, ref calls), TestContext.Current.CancellationToken);

        Assert.Equal((null, 3), (failure, calls));
    }

    [Fact]
    public async Task DeleteAsync_WhenTheLockNeverClears_AnswersTheLastFailureAfterEveryAttempt()
    {
        var calls = 0;

        var failure = await FileRetirement.DeleteAsync("Locked.cs", _ => LockedFor(int.MaxValue, ref calls), TestContext.Current.CancellationToken);

        Assert.Equal(("in use", FileRetirement.Attempts), (failure, calls));
    }

    private static void LockedFor(int failures, ref int calls)
    {
        if (++calls <= failures)
            throw new IOException("in use");
    }
}
