using System.Globalization;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class TouchedLinesTests
{
    private const string Diff = """
        diff --git a/src/Trading/OrderService.cs b/src/Trading/OrderService.cs
        --- a/src/Trading/OrderService.cs
        +++ b/src/Trading/OrderService.cs
        @@ -10,0 +11,3 @@
        +    public int Added() => 1;
        +
        +    public int AlsoAdded() => 2;
        """;

    [Fact]
    public void Covers_IsTrueOnlyForTheLinesTheDiffAdded()
    {
        var touched = TouchedLines.From(Diff, [], Root);

        Assert.True(touched.Covers("src/Trading/OrderService.cs", 11));
        Assert.True(touched.Covers("src/Trading/OrderService.cs", 13));
        Assert.False(touched.Covers("src/Trading/OrderService.cs", 10));
        Assert.False(touched.Covers("src/Trading/OrderService.cs", 14));
        Assert.False(touched.Covers("src/Trading/Other.cs", 11));
    }

    [Fact]
    public void Covers_ForAPureDeletion_TouchesNoSurvivingLine()
    {
        const string Deleted = """
        diff --git a/src/Trading/OrderService.cs b/src/Trading/OrderService.cs
        --- a/src/Trading/OrderService.cs
        +++ b/src/Trading/OrderService.cs
        @@ -12,2 +11,0 @@
        -    private const int NIF_TIP = 4;
        -
        """;
        var touched = TouchedLines.From(Deleted, [], Root);

        Assert.False(touched.Covers("src/Trading/OrderService.cs", 11));
        Assert.False(touched.Covers("src/Trading/OrderService.cs", 12));
        Assert.True(touched.Touches(Path.Combine(Root, "src/Trading/OrderService.cs")));
    }

    [Fact]
    public void Covers_ForAFileGitDoesNotTrack_IsTrueOnEveryLine()
    {
        var touched = TouchedLines.From(Diff, ["src/Trading/Fresh.cs"], Root);

        Assert.True(touched.Covers("src/Trading/Fresh.cs", 1));
        Assert.True(touched.Covers("src/Trading/Fresh.cs", 4000));
        Assert.True(touched.Covers(Path.Combine(Root, "src/Trading/Fresh.cs"), 7));
    }

    [Fact]
    public void Covers_TakesTheSamePathAbsoluteOrWorkspaceRelative()
    {
        var touched = TouchedLines.From(Diff, [], Root);

        Assert.True(touched.Covers(Path.GetFullPath(Path.Combine(Root, "src/Trading/OrderService.cs")), 12));
    }

    [Theory]
    [InlineData("TERSE101 info Policy tests\\Probe\\WideTests.cs:109:5: WideTests.Wide - 14 statements exceeds 10", "tests\\Probe\\WideTests.cs", 109)]
    [InlineData("CS8019 info DeadCode src/App/Program.cs:1:1: Unnecessary using directive.", "src/App/Program.cs", 1)]
    public void Locate_ReadsThePathAndLineOutOfARenderedRecord(string record, string path, int line)
    {
        var position = PolicyPosition.Locate(record);

        Assert.NotNull(position);
        Assert.Equal(path, position!.Value.Path);
        Assert.Equal(line, position.Value.Line);
    }

    [Fact]
    public void CoversRecord_KeepsARecordItCannotLocate_RatherThanHidingIt()
    {
        var touched = TouchedLines.From(Diff, [], Root);

        Assert.True(touched.CoversRecord("a record with no position at all"));
        Assert.True(touched.CoversRecord("TERSE101 info Policy src/Trading/OrderService.cs:11:5: OrderService.Added - too long"));
        Assert.False(touched.CoversRecord("TERSE101 info Policy src/Trading/OrderService.cs:40:5: OrderService.Old - too long"));
    }

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "terse-touched");

    [Fact]
    public void Covers_TakesAWindowsShapedRelativePath_TheWayARenderedRecordSpellsIt()
    {
        var touched = TouchedLines.From(Diff, ["src\\Trading\\Fresh.cs"], Root);

        Assert.True(touched.Covers("src\\Trading\\OrderService.cs", 12));
        Assert.False(touched.Covers("src\\Trading\\OrderService.cs", 40));
        Assert.True(touched.Covers("src/Trading/Fresh.cs", 4000));
    }

    [Fact]
    public void CoversRecord_ForARecordSpelledWithBackslashes_KeepsWhatTheTreeChangedAndDropsWhatItDidNot()
    {
        var touched = TouchedLines.From(Diff, [], Root);

        Assert.True(touched.CoversRecord("TERSE101 info Policy src\\Trading\\OrderService.cs:11:5: OrderService.Added - too long"));
        Assert.False(touched.CoversRecord("TERSE101 info Policy src\\Trading\\OrderService.cs:40:5: OrderService.Old - too long"));
    }

    [Fact]
    public void Spans_CoverTheAddedLinesOfATouchedFile_AllOfAnUntrackedOne_AndNoneOfAnUntouchedOne()
    {
        var touched = TouchedLines.From(Diff, ["src/Trading/Fresh.cs"], Root);
        var text = SourceText.From(string.Join("\n", Enumerable.Range(1, 20).Select(number => "line" + number.ToString(CultureInfo.InvariantCulture))));

        var spans = touched.Spans(Path.Combine(Root, "src/Trading/OrderService.cs"), text);

        Assert.Equal([TextSpan.FromBounds(text.Lines[10].Start, text.Lines[12].EndIncludingLineBreak)], spans);
        Assert.Null(touched.Spans(Path.Combine(Root, "src/Trading/Fresh.cs"), text));
        Assert.Empty(touched.Spans(Path.Combine(Root, "src/Trading/Other.cs"), text)!);
    }

    [Fact]
    public void Sources_NameEveryChangedFileAsTheRefHeldIt_AndSkipANewOne()
    {
        const string Moved = """
        diff --git a/src/Old.xaml b/src/New.xaml
        similarity index 90%
        rename from src/Old.xaml
        rename to src/New.xaml
        --- a/src/Old.xaml
        +++ b/src/New.xaml
        @@ -3,1 +2,0 @@
        -    <SolidColorBrush x:Key="Gone" />
        diff --git a/src/Dark.xaml b/src/Dark.xaml
        deleted file mode 100644
        --- a/src/Dark.xaml
        +++ /dev/null
        @@ -1,1 +0,0 @@
        -<ResourceDictionary />
        diff --git a/src/Fresh.xaml b/src/Fresh.xaml
        new file mode 100644
        --- /dev/null
        +++ b/src/Fresh.xaml
        @@ -0,0 +1,1 @@
        +<ResourceDictionary />
        """;

        var touched = TouchedLines.From(Moved, [], Root);

        Assert.Equal(["src/Old.xaml", "src/Dark.xaml"], touched.Sources);
        Assert.Equal(touched.Sources, touched.Folding([]).Sources);
    }
}
