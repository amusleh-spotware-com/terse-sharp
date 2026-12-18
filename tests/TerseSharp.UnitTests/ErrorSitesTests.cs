using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ErrorSitesTests
{
    [Fact]
    public void Describe_ErrorsInSeveralFiles_RanksTheFilesByCountAndFoldsTheRest()
    {
        var errors = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["CS0103 src/A.cs: The name 'x' does not exist"] = 2,
            ["CS0246 src/A.cs: The type 'Y' could not be found"] = 8,
            ["CS1002 tests/B.cs: ; expected"] = 3,
            ["CS0029 src/C.cs: Cannot convert"] = 1,
            ["CS0029 src/D.cs: Cannot convert"] = 1,
        };

        Assert.Equal("errors in scope: src/A.cs 10, tests/B.cs 3, src/C.cs 1 +1 more file(s)", ErrorSites.Describe(errors, introduced: 0));
    }

    [Fact]
    public void Describe_WhenTheEditIntroducedErrors_SaysNothingBecauseTheRejectionNamesThem() => Assert.Null(ErrorSites.Describe(new Dictionary<string, int> { ["CS0103 src/A.cs: x"] = 1 }, introduced: 1));

    [Fact]
    public void Joined_CountersAndSites_PutsTheSitesOnTheNextLine() => Assert.Equal("errors=+0 (2 in scope)\nerrors in scope: src/A.cs 2", ErrorSites.Joined("errors=+0 (2 in scope)", "errors in scope: src/A.cs 2"));

    [Fact]
    public void Remembered_ForTheSameSitesTwice_AnswersUnchangedWithTheSumOfTheirCounts()
    {
        Dictionary<string, int> errors = new(StringComparer.Ordinal) { ["first"] = 2, ["second"] = 1 };

        Assert.Equal(ErrorSites.Describe(errors, introduced: 0), ErrorSites.Remembered("root-same", errors, introduced: 0, verbose: false));
        Assert.Equal("errors in scope: unchanged (3)", ErrorSites.Remembered("root-same", errors, introduced: 0, verbose: false));
    }

    [Fact]
    public void Remembered_WithVerbose_ListsTheSitesEvenWhenUnchanged()
    {
        Dictionary<string, int> errors = new(StringComparer.Ordinal) { ["first"] = 2 };
        ErrorSites.Remembered("root-verbose", errors, introduced: 0, verbose: false);

        Assert.Equal(ErrorSites.Describe(errors, introduced: 0), ErrorSites.Remembered("root-verbose", errors, introduced: 0, verbose: true));
    }

    [Fact]
    public void Remembered_ForADifferentErrorSet_ListsItAgain()
    {
        Dictionary<string, int> before = new(StringComparer.Ordinal) { ["first"] = 2 };
        Dictionary<string, int> after = new(StringComparer.Ordinal) { ["first"] = 3 };
        ErrorSites.Remembered("root-different", before, introduced: 0, verbose: false);

        Assert.Equal(ErrorSites.Describe(after, introduced: 0), ErrorSites.Remembered("root-different", after, introduced: 0, verbose: false));
    }

    [Fact]
    public void Remembered_AfterAnAnswerThatPrintedNoSites_ListsThemAgain()
    {
        Dictionary<string, int> errors = new(StringComparer.Ordinal) { ["first"] = 2 };
        ErrorSites.Remembered("root-reset", errors, introduced: 0, verbose: false);
        ErrorSites.Remembered("root-reset", errors, introduced: 1, verbose: false);

        Assert.Equal(ErrorSites.Describe(errors, introduced: 0), ErrorSites.Remembered("root-reset", errors, introduced: 0, verbose: false));
    }

    [Fact]
    public void Remembered_InAnotherWorkspace_ListsTheSitesThoughTheyMatch()
    {
        Dictionary<string, int> errors = new(StringComparer.Ordinal) { ["first"] = 2 };
        ErrorSites.Remembered("root-one", errors, introduced: 0, verbose: false);

        Assert.Equal(ErrorSites.Describe(errors, introduced: 0), ErrorSites.Remembered("root-two", errors, introduced: 0, verbose: false));
    }
}
