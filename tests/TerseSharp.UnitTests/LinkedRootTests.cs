using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class LinkedRootTests : IDisposable
{
    private readonly string scratch = PathBoundary.RealDirectory(Directory.CreateTempSubdirectory("terse-linked-").FullName);

    public void Dispose() => Directory.Delete(scratch, recursive: true);

    [Theory]
    [InlineData("[/real/work/App.csproj]", "[/open/App.csproj]")]
    [InlineData("-p:Out=/real/work/out;/real/work/A.cs(1,2)", "-p:Out=/open/out;/open/A.cs(1,2)")]
    [InlineData("/real/work", "/open")]
    [InlineData("/real/worker/A.cs", "/real/worker/A.cs")]
    [InlineData("/other/real/work/A.cs", "/other/real/work/A.cs")]
    public void Swapped_ReplacesOnlyAWholeRoot(string text, string expected) =>
        Assert.Equal(expected, LinkedRoot.Swapped(text, "/real/work", "/open"));

    [Fact]
    public void From_ForARootBehindALinkedParent_RunsOnTheRealPathAndAnswersInTheOpenedOne()
    {
        var opened = LinkedWorkspace();
        var real = Path.Combine(scratch, "real", "work");
        var root = LinkedRoot.From(opened);
        var run = root.Restored(new ProcessRun(1, Path.Combine(real, "A.cs") + "(1,2): error CS1002: ; expected", 5, StandardOutput: real, StandardError: "none"));

        Assert.Equal(real, root.Real, ignoreCase: !OperatingSystem.IsLinux());
        Assert.Equal(["build", Path.Combine(root.Real, "App.slnx")], root.Followed(["build", Path.Combine(opened, "App.slnx")]));
        Assert.Equal(Path.Combine(opened, "A.cs") + "(1,2): error CS1002: ; expected", run.Output);
        Assert.Equal(opened, run.StandardOutput);
        Assert.Equal("none", run.StandardError);
    }

    [Fact]
    public void From_ForARootBehindNoLink_HandsBackTheSameArgumentsAndRun()
    {
        string[] arguments = ["build", Path.Combine(scratch, "App.slnx")];
        var run = new ProcessRun(0, scratch, 5);
        var root = LinkedRoot.From(scratch);

        Assert.Same(arguments, root.Followed(arguments));
        Assert.Same(run, root.Restored(run));
    }

    [Fact]
    public async Task Parse_ForAFrameUnderTheRealPathOfALinkedRoot_IsRelativeToTheOpenedOne()
    {
        var opened = LinkedWorkspace();
        var source = Path.Combine(scratch, "real", "work", "tests", "DeskTests.cs");
        var report = Path.Combine(scratch, "run.trx");

        await File.WriteAllTextAsync(report, $"""
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010"><Results>
            <UnitTestResult testId="1" testName="DeskTests.Opens" outcome="Failed"><Output><ErrorInfo><Message>no</Message><StackTrace>   at DeskTests.Opens() in {source}:line 12</StackTrace></ErrorInfo></Output></UnitTestResult>
            </Results></TestRun>
            """, TestContext.Current.CancellationToken);

        Assert.Equal("tests/DeskTests.cs:12", Assert.Single(TestResultParser.Parse([report], opened).Failures).Frame);
    }

    private string LinkedWorkspace()
    {
        var link = Path.Combine(scratch, "link");

        Directory.CreateDirectory(Path.Combine(scratch, "real", "work"));

        try
        {
            Directory.CreateSymbolicLink(link, Path.Combine(scratch, "real"));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Assert.Skip("this account may not create a directory symbolic link: " + exception.Message);
        }

        return Path.Combine(link, "work");
    }
}
