using System.Globalization;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SnippetSearchTests
{
    private const string Source = "class A\n{\n    public int Value()\n    {\n        return 1;\n    }\n}";

    private const string Dedented = "public int Value()\n{\n    return 1;\n}";

    [Fact]
    public void Find_ForADedentedAnchor_MatchesTheIndentedRegion()
    {
        var match = SnippetSearch.Find(Source, Dedented, 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Equal("    ", match.Indent);
        Assert.Equal(
            "    public int Value()\n    {\n        return 1;\n    }",
            Source[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForADedentedAnchorThatOccursTwice_ReportsBothOccurrences()
    {
        var twice = Source + "\n\nclass B\n{\n    public int Value()\n    {\n        return 1;\n    }\n}";

        Assert.Equal(2, SnippetSearch.Find(twice, Dedented, 1).Occurrences);
    }

    [Fact]
    public void Find_ForAnAnchorWhoseExtraPrefixIsNotWhitespace_DoesNotMatch()
    {
        const string Padded = "class A\n{\nzzzzint V()\nzzzz{\nzzzz    return 1;\nzzzz}\n}\n";

        Assert.Equal(0, SnippetSearch.Find(Padded, "int V()\n{\n    return 1;\n}", 1).Occurrences);
    }

    [Fact]
    public void Find_ForASingleLineAnchor_IsAnsweredByTheExactSearchWithNoIndent()
    {
        var match = SnippetSearch.Find("class A\n{\n    return 1;\n}\n", "return 1;", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Null(match.Indent);
    }

    [Fact]
    public void Find_ForAnExactMatch_ReportsNoIndent()
    {
        var match = SnippetSearch.Find("int V() => 1;\n", "int V() => 1;", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Null(match.Indent);
    }

    [Fact]
    public void Find_ForACrlfFileAndADedentedAnchor_MapsBackOntoTheOriginalOffsets()
    {
        const string Crlf = "class A\r\n{\r\n    int V()\r\n    {\r\n        return 1;\r\n    }\r\n}\r\n";
        var match = SnippetSearch.Find(Crlf, "int V()\n{\n    return 1;\n}", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Equal("    ", match.Indent);
        Assert.Equal("    int V()\r\n    {\r\n        return 1;\r\n    }", Crlf[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForAnAnchorEndingWithANewline_ConsumesTheFilesLineBreak()
    {
        const string Text = "class A\n{\n    int V()\n    {\n        return 1;\n    }\n}\n";
        var match = SnippetSearch.Find(Text, "int V()\n{\n    return 1;\n}\n", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Equal("    int V()\n    {\n        return 1;\n    }\n", Text[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForAnAnchorNoIndentationCanReconcile_StaysUnmatched() => Assert.Equal(0, SnippetSearch.Find(Source, "public int Other()\n{\n}", 1).Occurrences);

    [Fact]
    public void NearestRegion_ForAMultiLineAnchorThatDrifted_NamesTheRegionAndItsLineRange()
    {
        const string Text = "# Title\n\nalpha\nbravo\ncharlie\ndelta\n";
        var region = SnippetSearch.NearestRegion(Text, "alpha\nbravo\nECHO");

        Assert.Contains("lines 3-5", region, StringComparison.Ordinal);
        Assert.Contains("2 of the anchor's 3 lines match", region, StringComparison.Ordinal);
        Assert.Contains("startLine=3 endLine=5", region, StringComparison.Ordinal);
    }

    [Fact]
    public void NearestRegion_ForASingleLineAnchor_StaysSilentSoTheLineHitsAnswer() => Assert.Equal(string.Empty, SnippetSearch.NearestRegion("alpha\nbravo\n", "alpha"));

    [Fact]
    public void NearestRegion_WhenNoRegionResembles_StaysSilent() => Assert.Equal(string.Empty, SnippetSearch.NearestRegion("alpha\nbravo\ncharlie\n", "xxx\nyyy\nzzz"));

    [Fact]
    public void Find_ForTheSameBlockAtTwoDifferentIndents_ReportsBothSoTheEditIsRefused()
    {
        const string Twice = "class A\n{\n    int V()\n    {\n        return 1;\n    }\n}\n\nclass B\n{\n        int V()\n        {\n            return 1;\n        }\n}\n";
        var match = SnippetSearch.Find(Twice, "int V()\n{\n    return 1;\n}", 1);

        Assert.Equal(2, match.Occurrences);
        Assert.False(match.IsUnique);
    }

    [Fact]
    public void Find_ForATabIndentedFile_AdoptsTheTabAsTheIndent()
    {
        var match = SnippetSearch.Find("class A\n{\n\tint V()\n\t{\n\t\treturn 1;\n\t}\n}\n", "int V()\n{\n\treturn 1;\n}", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Equal("\t", match.Indent);
    }

    [Fact]
    public void Find_ForAnAnchorReachingPastTheEndOfTheFile_StaysUnmatched() => Assert.Equal(0, SnippetSearch.Find("    a\n    b\n", "a\nb\nc", 1).Occurrences);

    [Fact]
    public void Find_ForAnAnchorWhoseFirstLineIsBlank_StillAdoptsTheIndentFromTheFirstRealLine()
    {
        var match = SnippetSearch.Find("class A\n{\n\n    int V()\n    {\n        return 1;\n    }\n}\n", "\nint V()\n{\n    return 1;\n}", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Equal("    ", match.Indent);
    }

    [Fact]
    public void Find_WhenTheFileLineIsShorterThanTheAnchorLine_StaysUnmatched() => Assert.Equal(0, SnippetSearch.Find("class A\n{\n  int V()\n  {\n  }\n}\n", "int V()\n{\n    return 1;\n}", 1).Occurrences);

    [Fact]
    public void Find_ForAnAnchorWithoutTheBlankLinesItSpans_MatchesLooselyWithTheBlocksIndent()
    {
        var match = SnippetSearch.Find("    a();\n\n    b();\n", "a();\nb();", 1);

        Assert.True(match.Loose);
        Assert.Equal(1, match.Occurrences);
        Assert.Equal(0, match.Start);
        Assert.Equal("    a();\n\n    b();".Length, match.Length);
        Assert.Equal("    ", match.Indent);
    }

    [Fact]
    public void Find_ForAnAnchorDeeperThanTheFile_DoesNotMatchLoosely()
    {
        var match = SnippetSearch.Find("a();\n\nb();\n", "    a();\n    b();", 1);

        Assert.Equal(0, match.Occurrences);
        Assert.Equal(-1, match.Start);
    }

    [Fact]
    public void Find_ForADedentedAnchorEndingMidLine_MatchesThroughTheLinePrefixAtOneOffset()
    {
        const string Text = "class A\n{\n    void M()\n    {\n        return Call(a,\n            b) + 1;\n    }\n}\n";
        var match = SnippetSearch.Find(Text, "return Call(a,\n    b)", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Equal("        ", match.Indent);
        Assert.False(match.MidLine);
        Assert.Equal("        return Call(a,\n            b)", Text[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForADedentedAnchorStartingMidLine_StartsAtTheColumnAndFlagsMidLine()
    {
        const string Text = "class A\n{\n    int M() => Call(a,\n        b);\n}\n";
        var match = SnippetSearch.Find(Text, "Call(a,\n    b);", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.True(match.MidLine);
        Assert.Equal("    ", match.Indent);
        Assert.Equal("Call(a,\n        b);", Text[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForAnAnchorWhoseFirstLineLostItsIndentation_ReindentsTheRestByTheirCommonOffset()
    {
        const string Text = "class A\n{\n    void M()\n    {\n        if (x)\n        {\n            y();\n        }\n    }\n}\n";
        var match = SnippetSearch.Find(Text, "if (x)\n    {\n        y();\n    }", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.False(match.Loose);
        Assert.True(match.MidLine);
        Assert.Equal("    ", match.Indent);
        Assert.Equal("if (x)\n        {\n            y();\n        }", Text[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForAMidLineAnchorWhoseLinesDriftToDifferentDepths_StaysUnmatched() =>
        Assert.Equal(0, SnippetSearch.Find("    int M() => Call(a,\n        b,\n      c);\n", "Call(a,\n    b,\n    c);", 1).Occurrences);

    [Fact]
    public void Find_ForAMidLineAnchorThatFitsTwoPlaces_ReportsBothSoTheEditIsRefused()
    {
        var match = SnippetSearch.Find("    x = Call(a,\n        b);\n    y = Call(a,\n        b);\n", "Call(a,\n    b);", 1);

        Assert.Equal(2, match.Occurrences);
        Assert.False(match.IsUnique);
    }

    [Fact]
    public void Find_ForTheSecondOccurrenceOfADedentedAnchor_AnswersTheSecondRegion()
    {
        var twice = Source + "\n\nclass B\n{\n    public int Value()\n    {\n        return 1;\n    }\n}";
        var match = SnippetSearch.Find(twice, Dedented, 2);

        Assert.Equal(2, match.Occurrences);
        Assert.Equal(twice.LastIndexOf("    public int Value()", StringComparison.Ordinal), match.Start);
        Assert.Equal("    ", match.Indent);
    }

    [Fact]
    public void Find_ForAnAnchorStartingInsideTheLinesIndentation_WidensToTheLineAndCarriesTheMissingIndent()
    {
        const string Text = "class A\n{\n    void M()\n    {\n        Foo();\n    }\n}\n";
        var match = SnippetSearch.Find(Text, "    Foo();\n", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Equal("    ", match.Indent);
        Assert.Equal("        Foo();\n", Text[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Depth_TreatsExactlyTheCharactersCharIsWhiteSpaceAccepts_AsIndentation()
    {
        var differing = Enumerable.Range(0, char.MaxValue + 1)
            .Select(code => (char)code)
            .Where(character => (SnippetSearch.Depth([character]) is 1) != char.IsWhiteSpace(character)
                || (MemoryExtensions.IndexOfAnyWhiteSpace([character]) is 0) != char.IsWhiteSpace(character)
                || (MemoryExtensions.LastIndexOfAnyWhiteSpace([character]) is 0) != char.IsWhiteSpace(character))
            .Select(character => ((int)character).ToString("X4", CultureInfo.InvariantCulture))
            .ToArray();

        Assert.Empty(differing);
    }

    private const string Block = "class A\n{\n    void M()\n    {\n        var a = 1;\n        var b = 2;\n        var c = 3;\n    }\n}\n";

    [Fact]
    public void Find_ForAnAnchorWhoseFirstLineSitsDeeperThanTheFile_MatchesTheRestAtTheirCommonShift()
    {
        var match = SnippetSearch.Find(Block, "            var a = 1;\n    var b = 2;\n    var c = 3;", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.True(match.Shifted);
        Assert.True(match.MidLine);
        Assert.Equal("    ", match.Indent);
        Assert.Equal(0, match.Outdent);
        Assert.Equal("var a = 1;\n        var b = 2;\n        var c = 3;", Block[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForAnAnchorDeeperThanTheFileThroughout_MatchesWithAnOutdent()
    {
        var match = SnippetSearch.Find(Block, "            var a = 1;\n            var b = 2;", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.True(match.Shifted);
        Assert.Null(match.Indent);
        Assert.Equal(4, match.Outdent);
        Assert.Equal("var a = 1;\n        var b = 2;", Block[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForADeeperAnchorWhoseLinesDrift_StillMatchesNothing()
    {
        var match = SnippetSearch.Find(Block, "            var a = 1;\n    var b = 2;\n  var c = 3;", 1);

        Assert.Equal(0, match.Occurrences);
        Assert.Equal(-1, match.Start);
    }

    [Fact]
    public void Find_ForADeeperAnchorThatOccursTwice_CountsBothAndAnswersTheSecondOnRequest()
    {
        const string Text = "class A\n{\n    void M()\n    {\n        var a = 1;\n        var b = 2;\n    }\n\n    void N()\n    {\n        var a = 1;\n        var b = 2;\n    }\n}\n";
        var first = SnippetSearch.Find(Text, "            var a = 1;\n            var b = 2;", 1);
        var second = SnippetSearch.Find(Text, "            var a = 1;\n            var b = 2;", 2);

        Assert.Equal(2, first.Occurrences);
        Assert.False(first.IsUnique);
        Assert.Equal(Text.LastIndexOf("var a = 1;", StringComparison.Ordinal), second.Start);
    }

    [Fact]
    public void Find_ForACrlfFileAndADeeperFirstLine_MapsBackOntoTheOriginalOffsets()
    {
        var text = Block.ReplaceLineEndings("\r\n");
        var match = SnippetSearch.Find(text, "            var a = 1;\n    var b = 2;\n    var c = 3;", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.True(match.Shifted);
        Assert.Equal("    ", match.Indent);
        Assert.Equal("var a = 1;\r\n        var b = 2;\r\n        var c = 3;", text[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForAnAnchorWhoseFirstLineIsASuffixOfALongerIdentifier_IsNotMatchedByTheShiftedStage()
    {
        var match = SnippetSearch.Find("  foo_enabled: true\n  bar: 1\n", "enabled: true\n    bar: 1", 1);

        Assert.False(match.Shifted);
    }

    [Theory]
    [InlineData("  foo_enabled: true\n  bar: 1\n")]
    [InlineData("  fooenabled: true\n  bar: 1\n")]
    [InlineData("  foo9enabled: true\n  bar: 1\n")]
    public void Find_ForADedentedAnchorWhoseFirstLineIsTheTailOfALongerIdentifier_StaysUnmatched(string text)
    {
        var match = SnippetSearch.Find(text, "enabled: true\nbar: 1", 1);

        Assert.Equal(0, match.Occurrences);
        Assert.Equal(-1, match.Start);
    }

    [Theory]
    [InlineData("    bool M() => !Call(a,\n        b);\n", "Call(a,\n    b);", "Call(a,\n        b);")]
    [InlineData("    int M() => Call(a,\n        b);\n", "(a,\n    b);", "(a,\n        b);")]
    [InlineData("    int M() => Call(a,\n        b);\n", "Call(a,\n    b);", "Call(a,\n        b);")]
    public void Find_ForAMidLineHeadNotGluedToALongerIdentifier_StillMatchesMidLine(string text, string anchor, string expected)
    {
        var match = SnippetSearch.Find(text, anchor, 1);

        Assert.Equal(1, match.Occurrences);
        Assert.True(match.MidLine);
        Assert.Equal("    ", match.Indent);
        Assert.Equal(expected, text[match.Start..(match.Start + match.Length)]);
    }

    [Theory]
    [InlineData("  foo: x\n  bar: 10\n", "foo: x\nbar: 1")]
    [InlineData("  foo: x\n  bar: 1_0\n", "foo: x\nbar: 1")]
    [InlineData("  foo: x\n  enabled: falsey\n", "foo: x\nenabled: false")]
    public void Find_ForADedentedAnchorWhoseLastLineIsAPrefixOfALongerIdentifier_StaysUnmatched(string text, string anchor)
    {
        var match = SnippetSearch.Find(text, anchor, 1);

        Assert.Equal(0, match.Occurrences);
        Assert.Equal(-1, match.Start);
    }

    [Theory]
    [InlineData("  foo: x\n  bar: 1 # pinned\n", "foo: x\nbar: 1", "  foo: x\n  bar: 1")]
    [InlineData("  foo: x\n  bar: Call(a) + 1;\n", "foo: x\nbar: Call(a)", "  foo: x\n  bar: Call(a)")]
    [InlineData("  foo: x\n  bar: base-line\n", "foo: x\nbar: base", "  foo: x\n  bar: base")]
    public void Find_ForADedentedAnchorWhoseLastLineEndsAtAnIdentifierBoundary_StillMatchesThroughTheLinePrefix(string text, string anchor, string expected)
    {
        var match = SnippetSearch.Find(text, anchor, 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Equal("  ", match.Indent);
        Assert.Equal(expected, text[match.Start..(match.Start + match.Length)]);
    }

    [Fact]
    public void Find_ForADedentedAnchorWhoseFirstLineIsTheTailOfAKebabKey_StillMatchesMidLine()
    {
        const string Text = "  foo-enabled: true\n  bar: 1\n";
        var match = SnippetSearch.Find(Text, "enabled: true\nbar: 1", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.True(match.MidLine);
        Assert.Equal("enabled: true\n  bar: 1", Text[match.Start..(match.Start + match.Length)]);
    }

    [Theory]
    [InlineData("    public int Value()\n...\n    }", "    public int Value()\n    {\n        return 1;\n    }", null)]
    [InlineData("public int Value()\n...\n    }", "public int Value()\n    {\n        return 1;\n    }", null)]
    [InlineData("public int Value()\n...\n}", "    public int Value()\n    {\n        return 1;\n    }", "    ")]
    [InlineData("public int Value()\n{\n  ...\n}\n", "    public int Value()\n    {\n        return 1;\n    }\n", "    ")]
    public void Find_ForAnAnchorWhoseMiddleIsElided_SpansToTheNextMatchOfItsLastLines(string needle, string expected, string? indent)
    {
        foreach (var text in new[] { Source, Source.ReplaceLineEndings("\r\n") })
        {
            var match = SnippetSearch.Find(text, needle, 1);

            Assert.Equal(1, match.Occurrences);
            Assert.Equal(indent, match.Indent);
            Assert.Equal(expected, text.Substring(match.Start, match.Length).ReplaceLineEndings("\n"));
        }
    }

    [Fact]
    public void Find_ForALiteralLineOfThreeDots_MatchesItExactlyBeforeItStandsForAnything()
    {
        const string Text = "a\nx\nb\na\n...\nb\n";
        var match = SnippetSearch.Find(Text, "a\n...\nb", 1);

        Assert.Equal(1, match.Occurrences);
        Assert.Equal("a\n...\nb", Text.Substring(match.Start, match.Length));
    }

    [Theory]
    [InlineData("switch (x)\n{\n    case 1:\n        break;\n    case 2:\n        break;\n}\n", "switch (x)\n...\n        break;")]
    [InlineData("head\na\ntail\nhead\nb\ntail\n", "head\n...\ntail")]
    public void Find_ForAnElidedAnchorWithTwoPossibleSpans_ReportsBothSoTheEditIsRefused(string text, string needle) =>
        Assert.Equal(2, SnippetSearch.Find(text, needle, 1).Occurrences);

    [Theory]
    [InlineData("...\nb")]
    [InlineData("a\n...")]
    [InlineData("a\n...\nc\n...\ne")]
    [InlineData("e\n...\na")]
    public void Find_ForAnElidedAnchorWithAMissingOrSecondGap_StaysUnmatched(string needle) =>
        Assert.Equal(0, SnippetSearch.Find("a\nb\nc\nd\ne\n", needle, 1).Occurrences);

    [Theory]
    [InlineData("    void A()\n...\n        Check(1);\n    }", 0)]
    [InlineData("void A()\n...\n    Check(1);\n}", 0)]
    [InlineData("    void A()\n...\n        Check(2);\n    }", 1)]
    [InlineData("    void B(\n...\n        Check(1);\n    }", 1)]
    public void Find_ForAnElidedAnchorWhoseTailOnlyExistsInTheNextMember_StaysUnmatched(string needle, int expected)
    {
        const string Text = "class T\n{\n    void A()\n    {\n        Check(2);\n    }\n\n    void B(\n        int value)\n    {\n        Check(1);\n    }\n}\n";

        Assert.Equal(expected, SnippetSearch.Find(Text, needle, 1).Occurrences);
    }

    [Fact]
    public void AtOwnIndent_ForAnIndentedAnchorADeeperCopyAlsoContains_AnswersOnlyTheLineThatStartsWithIt()
    {
        const string Text = "class A\n{\n    int V = 1;\n    void M()\n    {\n        int V = 1;\n    }\n}\n";
        const string Anchor = "    int V = 1;";

        var all = SnippetSearch.Find(Text, Anchor, 1);
        var own = SnippetSearch.AtOwnIndent(Text, Anchor);

        Assert.Equal(2, all.Occurrences);
        Assert.True(own.IsUnique);
        Assert.Equal(Text.IndexOf(Anchor, StringComparison.Ordinal), own.Start);
        Assert.Equal(Anchor.Length, own.Length);
    }

    [Fact]
    public void AtOwnIndent_ForTwoLinesThatBothStartWithTheAnchor_CountsBothSoTheEditStaysRefused()
    {
        var own = SnippetSearch.AtOwnIndent("    int V = 1;\n    int V = 1;\n        int V = 1;\n", "    int V = 1;");

        Assert.Equal(2, own.Occurrences);
        Assert.Equal(-1, own.Start);
    }

    [Fact]
    public void AtOwnIndent_ForAnAnchorWithNoIndentation_LeavesTheChoiceToTheExactSearch()
    {
        var own = SnippetSearch.AtOwnIndent("int V = 1;\n    int V = 1;\n", "int V = 1;");

        Assert.Equal(0, own.Occurrences);
        Assert.Equal(-1, own.Start);
    }

    [Fact]
    public void AtOwnIndent_ForACrlfFile_MapsTheLineStartBackOntoTheOriginalOffset()
    {
        const string Text = "{\r\n    a();\r\n    {\r\n        a();\r\n    }\r\n}\r\n";

        var own = SnippetSearch.AtOwnIndent(Text, "    a();");

        Assert.True(own.IsUnique);
        Assert.Equal(3, own.Start);
        Assert.Equal(8, own.Length);
    }

    [Theory]
    [InlineData("    public int X => 1;\n...\n        Check(1);\n    }", 0)]
    [InlineData("    public int P { get; set; }\n...\n        Check(1);\n    }", 0)]
    [InlineData("    void B()\n...\n        Check(1);\n    }", 1)]
    [InlineData("    public int X => 1;\n...\n    }", 1)]
    public void Find_ForAnElidedAnchorWhoseHeadIsAOneLineMember_DoesNotReachIntoTheNextMember(string needle, int expected)
    {
        const string Text = "class T\n{\n    public int X => 1;\n\n    public int P { get; set; }\n\n    void B()\n    {\n        Check(1);\n    }\n}\n";

        Assert.Equal(expected, SnippetSearch.Find(Text, needle, 1).Occurrences);
    }

    [Theory]
    [InlineData("probe.py", true)]
    [InlineData("probe.PYI", true)]
    [InlineData("ci.yml", true)]
    [InlineData("ci.yaml", true)]
    [InlineData("notes.md", false)]
    [InlineData("Order.cs", false)]
    public void Literal_ForEachExtension_AnswersWhetherALoneEllipsisIsContent(string path, bool expected) =>
        Assert.Equal(expected, ElidedSearch.Literal(path));

    [Fact]
    public void Stub_ForAStaleStubAnchorWhoseBodyWasWrittenSince_RefusesItAndForTheStubItselfAnswersNothing()
    {
        const string Written = "def f():\n    return 1\n\ndef g():\n    pass\n";
        const string Stubbed = "def f():\n    ...\n\ndef g():\n    pass\n";
        const string Anchor = "def f():\n    ...\n\ndef g():";

        Assert.Contains("a line of only ... is content", ElidedSearch.Stub(Written, Anchor, 0)?.Message, StringComparison.Ordinal);
        Assert.Null(ElidedSearch.Stub(Stubbed, Anchor, 0));
        Assert.Null(ElidedSearch.Stub(Written, "def f():\n    return 1", 0));
    }

    [Theory]
    [InlineData(null, 4, 11)]
    [InlineData("prepend", 9, 0)]
    [InlineData("append", 15, 0)]
    public void Within_ForEachPlacement_SpansTheTextTheSectionEditRewrites(string? place, int start, int length)
    {
        var span = SectionSpan.Within("# T\n## A\na\nend\n## B\nkeep\n", "## A", place, 0);

        Assert.Equal((start, length), (span.Start, span.Length));
    }

    [Theory]
    [InlineData("## Missing")]
    [InlineData(null)]
    public void Within_ForAHeadingTheTextLacks_AnswersNoSpan(string? heading) =>
        Assert.Equal(-1, SectionSpan.Within("# T\n## A\na\n", heading, null, 0).Start);

    [Fact]
    public void Within_ForASectionPath_SpansTheChildInsideItsParent()
    {
        var span = SectionSpan.Within("# T\n## A\n### B\nb\n## C\n### B\nc\n", "## C > ### B", null, 0);

        Assert.Equal((22, 8), (span.Start, span.Length));
    }
}
