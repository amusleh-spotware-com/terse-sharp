using System.Globalization;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class DocumentOutlineTests
{
    private const string Changelog = """
        # Changelog

        ## [Unreleased]

        ### Added

        - one

        ## [1.0.0]

        ### Added

        - two
        """;

    [Fact]
    public void Locate_ForARepeatedHeadingWithNoOccurrence_NamesTheIndexAndWhereEachCandidateStarts()
    {
        var located = DocumentOutline.Locate(DocumentOutline.Headings(Changelog), "### Added");

        Assert.False(located.IsOk);
        Assert.Equal("'### Added' names 2 sections", located.Error!.Message);
        Assert.Contains("occurrence=1..2", located.Error!.Remedy, StringComparison.Ordinal);
        Assert.Contains("1:line 5", located.Error!.Remedy, StringComparison.Ordinal);
        Assert.Contains("2:line 11", located.Error!.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void Locate_WithAnOccurrence_PicksThatSectionRatherThanTheFirst()
    {
        var sections = DocumentOutline.Headings(Changelog);

        Assert.Equal(5, DocumentOutline.Locate(sections, "### Added", 1).Value.StartLine);
        Assert.Equal(11, DocumentOutline.Locate(sections, "### Added", 2).Value.StartLine);
    }

    [Fact]
    public void Locate_WithAnOccurrencePastTheLast_NamesTheRangeItCouldHavePicked()
    {
        var located = DocumentOutline.Locate(DocumentOutline.Headings(Changelog), "### Added", 3);

        Assert.False(located.IsOk);
        Assert.Contains("occurrence=3 does not exist", located.Error!.Message, StringComparison.Ordinal);
        Assert.Contains("between 1 and 2", located.Error!.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void Locate_ForAHeadingThatOccursOnce_StillResolvesWithNoOccurrence()
    {
        var located = DocumentOutline.Locate(DocumentOutline.Headings(Changelog), "## [Unreleased]");

        Assert.True(located.IsOk);
        Assert.Equal(3, located.Value.StartLine);
    }

    [Fact]
    public void Locate_ForMoreCandidatesThanItLists_SaysHowManyItDropped()
    {
        var many = string.Join("\n\n", Enumerable.Range(0, 15).Select(index => "### Added\n\n- " + index.ToString(CultureInfo.InvariantCulture)));
        var located = DocumentOutline.Locate(DocumentOutline.Headings(many), "### Added");

        Assert.False(located.IsOk);
        Assert.Contains("occurrence=1..15", located.Error!.Remedy, StringComparison.Ordinal);
        Assert.Contains("+3 more", located.Error!.Remedy, StringComparison.Ordinal);
    }

    private const string Nested = """
        # Notes

        ## [Unreleased]

        ### Added

        ```text
        ## not a heading
        ```

        ### Fixed

        - two

        ## [1.0.0]

        ### Added

        - three
        """;

    [Fact]
    public void Headings_ForASectionWithMoreThanOneChild_StillEndsItAtTheNextSectionOfItsOwnLevel()
    {
        var sections = DocumentOutline.Headings(Nested);

        Assert.Equal(6, sections.Count);
        Assert.Equal((3, 14), Bounds(sections, "## [Unreleased]"));
        Assert.Equal((5, 10), Bounds(sections, "### Added", 1));
        Assert.Equal((11, 14), Bounds(sections, "### Fixed"));
        Assert.Equal((15, 19), Bounds(sections, "## [1.0.0]"));
    }

    private static (int StartLine, int EndLine) Bounds(IReadOnlyList<DocumentSection> sections, string heading, int occurrence = 0)
    {
        var located = DocumentOutline.Locate(sections, heading, occurrence).Value;

        return (located.StartLine, located.EndLine);
    }

    [Fact]
    public void Resolve_ForAPathWhoseChildTitleRepeatsInAnotherVersion_AnswersTheOneInsideTheParent()
    {
        var resolved = DocumentOutline.Resolve(DocumentOutline.Headings(Changelog), "## [1.0.0] > ### Added", 0, create: false);

        Assert.True(resolved.IsOk);
        Assert.Equal(11, resolved.Value.Section.StartLine);
        Assert.Null(resolved.Value.Created);
    }

    [Fact]
    public void Resolve_ForAnAbsentChildThatMayBeCreated_AnswersTheParentAndTheHeadingToCreate()
    {
        var resolved = DocumentOutline.Resolve(DocumentOutline.Headings(Changelog), "## [Unreleased] > ### Fixed", 0, create: true);

        Assert.True(resolved.IsOk);
        Assert.Equal(3, resolved.Value.Section.StartLine);
        Assert.Equal("### Fixed", resolved.Value.Created);
    }

    [Fact]
    public void Resolve_ForAnAbsentChildThatMayNotBeCreated_NamesTheParentAndTheHeadingsItHolds()
    {
        var resolved = DocumentOutline.Resolve(DocumentOutline.Headings(Changelog), "## [Unreleased] > ### Fixed", 0, create: false);

        Assert.False(resolved.IsOk);
        Assert.Equal("no section titled '### Fixed' under '## [Unreleased]'", resolved.Error!.Message);
        Assert.Contains("place=append", resolved.Error.Remedy, StringComparison.Ordinal);
        Assert.Contains("headings: ### Added", resolved.Error.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_ForAChildNoDeeperThanItsParent_IsRefusedEvenWhenItMayBeCreated()
    {
        var resolved = DocumentOutline.Resolve(DocumentOutline.Headings(Changelog), "## [Unreleased] > ## Fixed", 0, create: true);

        Assert.False(resolved.IsOk);
        Assert.Contains("e.g. '## [Unreleased] > ### Fixed'", resolved.Error!.Remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void Resolve_ForAHeadingWhoseTitleCarriesAnAngleBracket_IsLookedUpWhole()
    {
        var resolved = DocumentOutline.Resolve(DocumentOutline.Headings("## A > B\n\ntext\n"), "## A > B", 0, create: false);

        Assert.True(resolved.IsOk);
        Assert.Equal(1, resolved.Value.Section.StartLine);
        Assert.Null(resolved.Value.Created);
    }
}
