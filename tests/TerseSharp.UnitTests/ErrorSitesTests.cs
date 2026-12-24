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

        Assert.Equal("errors in scope: src/A.cs 10 CS0246+1, tests/B.cs 3 CS1002, src/C.cs 1 CS0029 +1 more file(s)", ErrorSites.Describe(errors, introduced: 0));
    }

    [Fact]
    public void Describe_ForErrorsTheGreenBuildDidNotHave_SaysHowManyArePhantomAndTheRepeatKeepsTheLabel()
    {
        const string Unreal = "CS0103 src/A.cs: The name 'Generated' does not exist";
        var errors = new Dictionary<string, int>(StringComparer.Ordinal) { [Unreal] = 2, ["CS0029 src/B.cs: Cannot convert"] = 1 };
        var all = ErrorSites.Describe(new Dictionary<string, int>(StringComparer.Ordinal) { [Unreal] = 2 }, introduced: 0, new HashSet<string> { Unreal });

        Assert.StartsWith("errors in scope: src/A.cs 2 CS0103, src/B.cs 1 CS0029 - 2 PHANTOM: ", ErrorSites.Describe(errors, introduced: 0, new HashSet<string> { Unreal }), StringComparison.Ordinal);
        Assert.StartsWith("errors in scope: src/A.cs 2 CS0103 - all PHANTOM: ", all, StringComparison.Ordinal);
        Assert.DoesNotContain("PHANTOM", ErrorSites.Describe(errors, introduced: 0, new HashSet<string>()), StringComparison.Ordinal);

        ErrorSites.Recalled("root-phantom", all, 2, verbose: false);

        Assert.Equal("errors in scope: unchanged (2, PHANTOM)", ErrorSites.Recalled("root-phantom", all, 2, verbose: false));
    }

    [Fact]
    public void Describe_WhenTheEditIntroducedErrors_SaysNothingBecauseTheRejectionNamesThem() => Assert.Null(ErrorSites.Describe(new Dictionary<string, int> { ["CS0103 src/A.cs: x"] = 1 }, introduced: 1));

    [Fact]
    public void Joined_CountersAndSites_PutsTheSitesOnTheNextLine() => Assert.Equal("errors=+0 (2 in scope)\nerrors in scope: src/A.cs 2", ErrorSites.Joined("errors=+0 (2 in scope)", "errors in scope: src/A.cs 2"));

    [Fact]
    public void Recalled_ForTheSameSitesTwice_AnswersUnchangedWithTheirCount()
    {
        var sites = ErrorSites.Describe(new Dictionary<string, int>(StringComparer.Ordinal) { ["first"] = 2, ["second"] = 1 }, introduced: 0);

        Assert.Equal(sites, ErrorSites.Recalled("root-same", sites, 3, verbose: false));
        Assert.Equal("errors in scope: unchanged (3)", ErrorSites.Recalled("root-same", sites, 3, verbose: false));
    }

    [Fact]
    public void Recalled_WithVerbose_ListsTheSitesEvenWhenUnchanged()
    {
        var sites = ErrorSites.Describe(new Dictionary<string, int>(StringComparer.Ordinal) { ["first"] = 2 }, introduced: 0);
        ErrorSites.Recalled("root-verbose", sites, 2, verbose: false);

        Assert.Equal(sites, ErrorSites.Recalled("root-verbose", sites, 2, verbose: true));
    }

    [Fact]
    public void Recalled_ForADifferentErrorSet_ListsItAgain()
    {
        var before = ErrorSites.Describe(new Dictionary<string, int>(StringComparer.Ordinal) { ["first"] = 2 }, introduced: 0);
        var after = ErrorSites.Describe(new Dictionary<string, int>(StringComparer.Ordinal) { ["first"] = 3 }, introduced: 0);
        ErrorSites.Recalled("root-different", before, 2, verbose: false);

        Assert.Equal(after, ErrorSites.Recalled("root-different", after, 3, verbose: false));
    }

    [Fact]
    public void Recalled_AfterAnAnswerThatPrintedNoSitesOrAForget_ListsThemAgain()
    {
        var sites = ErrorSites.Describe(new Dictionary<string, int>(StringComparer.Ordinal) { ["first"] = 2 }, introduced: 0);
        ErrorSites.Recalled("root-reset", sites, 2, verbose: false);
        ErrorSites.Recalled("root-reset", null, 2, verbose: false);

        Assert.Equal(sites, ErrorSites.Recalled("root-reset", sites, 2, verbose: false));

        ErrorSites.Forget("root-reset");

        Assert.Equal(sites, ErrorSites.Recalled("root-reset", sites, 2, verbose: false));
    }

    [Fact]
    public void Recalled_InAnotherWorkspaceOrWithNoRoot_ListsTheSitesThoughTheyMatch()
    {
        var sites = ErrorSites.Describe(new Dictionary<string, int>(StringComparer.Ordinal) { ["first"] = 2 }, introduced: 0);
        ErrorSites.Recalled("root-one", sites, 2, verbose: false);

        Assert.Equal(sites, ErrorSites.Recalled("root-two", sites, 2, verbose: false));
        Assert.Equal(sites, ErrorSites.Recalled(null, sites, 2, verbose: false));
    }
}
