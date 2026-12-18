using System.Text;
using Microsoft.CodeAnalysis;

namespace TerseSharp.E2ETests;

[Collection(nameof(TerseServerCollection))]
public sealed class EditErgonomicsE2ETests(TerseServerFixture server)
{
    [Fact]
    public async Task AddMember_WithTwoMutuallyReferencingMembers_LandsThemInOneEdit()
    {
        var text = await server.CallAsync("add_member", new()
        {
            ["typeSymbolId"] = "T:Fixture.Trading.OrderService",
            ["declaration"] = "private static int Doubled(int value) => Halved(value) * 4;\n\nprivate static int Halved(int value) => value / 2;",
            ["dryRun"] = true,
        });

        Assert.Contains("Doubled", text, StringComparison.Ordinal);
        Assert.Contains("Halved", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbol_WithTwoOverloads_ReplacesTheTargetWithBoth()
    {
        var text = await server.CallAsync("replace_symbol", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Unused",
            ["declaration"] = "public int Unused() => 7;\n\npublic int Unused(int extra) => 7 + extra;",
            ["dryRun"] = true,
            ["allowErrors"] = true,
        });

        Assert.DoesNotContain("is not exactly one member", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_OnAnExpressionBodiedMember_AcceptsABareExpression()
    {
        var text = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Unused",
            ["body"] = "42",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CS0161", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task XamlStyles_CapsItsResultsAndSaysSo()
    {
        var text = await server.CallAsync("xaml_styles", new()
        {
            ["typeName"] = "Button",
            ["maxResults"] = 1,
        });

        Assert.StartsWith("1/3 styles truncated", text, StringComparison.Ordinal);
        Assert.DoesNotContain("ERROR", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadText_WithAnAbsolutePathOutsideTheWorkspace_ReadsItAndSaysSo()
    {
        var outside = Path.Combine(Path.GetTempPath(), "terse-outside-workspace.md");

        await File.WriteAllTextAsync(outside, "# Outside\n\nbody\n", TestContext.Current.CancellationToken);

        try
        {
            var text = await server.CallAsync("read_text", new() { ["path"] = outside });

            Assert.Contains("outside-workspace", text, StringComparison.Ordinal);
            Assert.Contains("# Outside", text, StringComparison.Ordinal);
            Assert.DoesNotContain("AmbiguousWorkspace", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public async Task WriteText_OutsideTheWorkspace_IsStillRefused()
    {
        var outside = Path.Combine(Path.GetTempPath(), "terse-outside-write.md");
        var text = await server.CallAsync("write_text", new()
        {
            ["path"] = outside,
            ["content"] = "no",
        });

        Assert.StartsWith("ERROR", text, StringComparison.Ordinal);
        Assert.False(File.Exists(outside));
    }

    [Fact]
    public async Task EditText_WithSeveralEdits_AppliesThemAllAsOneWrite()
    {
        const string Probe = "terse-batch-edit-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "alpha\nbeta\ngamma\n" });
        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                new Dictionary<string, object?> { ["oldText"] = "alpha", ["newText"] = "ALPHA" },
                new Dictionary<string, object?> { ["oldText"] = "gamma", ["newText"] = "GAMMA" },
                },
            });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe });

            Assert.Contains("edits=2/2", applied, StringComparison.Ordinal);
            Assert.DoesNotContain("FAILED", applied, StringComparison.Ordinal);
            Assert.Contains("ALPHA", after, StringComparison.Ordinal);
            Assert.Contains("GAMMA", after, StringComparison.Ordinal);
            Assert.Contains("beta", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WhenOneEditOfABatchDoesNotMatch_LandsTheRestAndNamesTheFailure()
    {
        const string Probe = "terse-batch-edit-partial-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "alpha\nbeta\n" });
        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                new Dictionary<string, object?> { ["oldText"] = "alpha", ["newText"] = "ALPHA" },
                new Dictionary<string, object?> { ["oldText"] = "nowhere", ["newText"] = "x" },
                },
            });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe });

            Assert.Contains("edits=1/2", applied, StringComparison.Ordinal);
            Assert.Contains("FAILED edit 2", applied, StringComparison.Ordinal);
            Assert.Contains("matched 0 times", applied, StringComparison.Ordinal);
            Assert.Contains("remedy:", applied, StringComparison.Ordinal);
            Assert.Contains("ALPHA", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithMoreEditsThanTheCap_AppliesTheFirstTwentyFiveAndHoldsTheRest()
    {
        const string Probe = "terse-batch-cap-probe.md";
        var names = Enumerable.Range(10, 27).Select(index => "alpha" + index.ToString(CultureInfo.InvariantCulture)).ToArray();
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = string.Join('\n', names) + "\n" });
        try
        {
            var edits = names.Select(name => (object)new Dictionary<string, object?> { ["oldText"] = name, ["newText"] = name + " beta" }).ToArray();
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = edits });
            var last = applied.Split('\n')[^1].TrimEnd('\r');

            Assert.Contains("edits=25/25", applied, StringComparison.Ordinal);
            Assert.Contains("held 2 edit(s) past the 25th", applied, StringComparison.Ordinal);
            Assert.StartsWith("retryWith=r", last, StringComparison.Ordinal);

            var replayed = await server.CallAsync("edit_text", new() { ["retryWith"] = last["retryWith=".Length..] });
            var after = await File.ReadAllTextAsync(Path.Combine(TerseServerFixture.FixtureRoot, Probe), TestContext.Current.CancellationToken);

            Assert.Contains("edits=2/2", replayed, StringComparison.Ordinal);
            Assert.Equal(string.Join('\n', names.Select(name => name + " beta")) + "\n", after.ReplaceLineEndings("\n"));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithNeitherNewTextNorEdits_NamesBothSpellings()
    {
        var text = await server.CallAsync("edit_text", new() { ["path"] = "appsettings.json", ["oldText"] = "100" });

        Assert.Contains("ERROR", text, StringComparison.Ordinal);
        Assert.Contains("newText", text, StringComparison.Ordinal);
        Assert.Contains("edits", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WhenTheAnchorMatchesSeveralTimes_ShowsTheCandidateLines()
    {
        const string Probe = "terse-occurrence-probe.md";
        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "| row |\n| keep |\n| row |\n| keep |\n| row |\n",
        });
        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "| row |",
                ["newText"] = "| picked |",
            });

            Assert.Contains("matched 3 times", refused, StringComparison.Ordinal);
            Assert.Contains("occurrence=1  line 1:", refused, StringComparison.Ordinal);
            Assert.Contains("occurrence=3  line 5:", refused, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task ASuccessfulEdit_DoesNotRepeatTheFileCountAboveThePerFileLine()
    {
        var applied = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Unused",
            ["body"] = "=> 8;",
        });
        var restored = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "M:Fixture.Trading.OrderService.Unused",
            ["body"] = "=> 7;",
        });

        Assert.DoesNotContain("files changed", applied, StringComparison.Ordinal);
        Assert.Contains("OrderService.cs  changedLines=", applied, StringComparison.Ordinal);
        Assert.Contains("changedLines=", restored, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithBothATopLevelEditAndABatch_RefusesInsteadOfDroppingOne()
    {
        const string Probe = "terse-batch-plus-single-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "alpha\nbeta\n" });
        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "alpha",
                ["newText"] = "ALPHA",
                ["edits"] = new object[]
                {
                new Dictionary<string, object?> { ["oldText"] = "beta", ["newText"] = "BETA" },
                },
            });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe });

            Assert.Contains("ERROR", refused, StringComparison.Ordinal);
            Assert.Contains("silently dropped", refused, StringComparison.Ordinal);
            Assert.Contains("alpha", after, StringComparison.Ordinal);
            Assert.Contains("beta", after, StringComparison.Ordinal);
            Assert.DoesNotContain("BETA", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task Section_WhenTheHeadingRepeats_IsPickedWithOccurrenceRatherThanAnAnchor()
    {
        const string Probe = "terse-section-occurrence-probe.md";
        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "# Changelog\n\n## [Unreleased]\n\n### Added\n\n- one\n\n## [1.0.0]\n\n### Added\n\n- two\n",
        });
        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["section"] = "### Added",
                ["place"] = "prepend",
                ["newText"] = "- fresh\n",
            });

            Assert.Contains("'### Added' names 2 sections", refused, StringComparison.Ordinal);
            Assert.Contains("occurrence=1..2", refused, StringComparison.Ordinal);
            Assert.Contains("1:line 5", refused, StringComparison.Ordinal);

            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["section"] = "### Added",
                ["occurrence"] = 1,
                ["place"] = "prepend",
                ["newText"] = "- fresh\n",
            });

            Assert.Contains("changedLines=", applied, StringComparison.Ordinal);

            var second = await server.CallAsync("read_text", new()
            {
                ["path"] = Probe,
                ["section"] = "### Added",
                ["occurrence"] = 2,
                ["verbose"] = true,
            });

            Assert.Contains("- two", second, StringComparison.Ordinal);
            Assert.DoesNotContain("- fresh", second, StringComparison.Ordinal);

            var first = await server.CallAsync("read_text", new()
            {
                ["path"] = Probe,
                ["section"] = "### Added",
                ["occurrence"] = 1,
                ["verbose"] = true,
            });

            Assert.Contains("- fresh", first, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task ReadText_WithAnOccurrenceAndNoSection_RefusesInsteadOfIgnoringIt()
    {
        var text = await server.CallAsync("read_text", new()
        {
            ["path"] = "notes.md",
            ["occurrence"] = 2,
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("no section was passed", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WhereEveryEntryCarriesItsOwnPath_NeedsNoTopLevelPath()
    {
        const string First = "terse-i282-first.md";
        const string Second = "terse-i282-second.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["path"] = First, ["content"] = "alpha\n" },
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["path"] = Second, ["content"] = "beta\n" },
        },
        });

        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new[]
                {
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["path"] = First, ["oldText"] = "alpha", ["newText"] = "ALPHA" },
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["path"] = Second, ["oldText"] = "beta", ["newText"] = "BETA" },
            },
            });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains(First, applied, StringComparison.Ordinal);
            Assert.Contains(Second, applied, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["paths"] = new[] { First, Second }, ["verbose"] = true });

            Assert.Contains("ALPHA", read, StringComparison.Ordinal);
            Assert.Contains("BETA", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = First, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Second, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAPathlessEntryAndNoTopLevelPath_NamesTheEntryItCannotPlace()
    {
        var text = await server.CallAsync("edit_text", new()
        {
            ["edits"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["path"] = "notes.md", ["oldText"] = "a", ["newText"] = "b" },
            new Dictionary<string, object?>(StringComparer.Ordinal) { ["oldText"] = "c", ["newText"] = "d" },
        },
        });

        Assert.Contains("edits[1] carries no path", text, StringComparison.Ordinal);
        Assert.Contains("remedy:", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithNeitherAPathNorEdits_StillNamesPath()
    {
        var text = await server.CallAsync("edit_text", new() { ["oldText"] = "a", ["newText"] = "b" });

        Assert.Contains("'path' is required", text, StringComparison.Ordinal);
        Assert.Contains("every entry declares its own path", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithToPath_MovesTheSectionIntoTheOtherFileInOneWrite()
    {
        const string Source = "terse-i285-open.md";
        const string Target = "terse-i285-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Source,
                ["content"] = "# Backlog\n\n## Open\n\n| Finding |\n|---|\n| one |\n\n## Notes\n\nkeep me\n",
            },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Target,
                ["content"] = "# Archive\n\n## Closed\n\n| Finding |\n|---|\n",
            },
        },
        });

        try
        {
            var moved = await server.CallAsync("edit_text", new()
            {
                ["path"] = Source,
                ["section"] = "## Open",
                ["toPath"] = Target,
            });

            Assert.DoesNotContain("ERROR", moved, StringComparison.Ordinal);
            Assert.DoesNotContain("@@", moved, StringComparison.Ordinal);
            Assert.Contains(Source, moved, StringComparison.Ordinal);
            Assert.Contains(Target, moved, StringComparison.Ordinal);
            Assert.Contains("changedLines=", moved, StringComparison.Ordinal);

            var after = await server.CallAsync("read_text", new() { ["paths"] = new[] { Source, Target }, ["verbose"] = true });

            Assert.Contains("## Notes", after, StringComparison.Ordinal);
            Assert.Contains("keep me", after, StringComparison.Ordinal);
            Assert.Contains("## Closed", after, StringComparison.Ordinal);
            Assert.Contains("## Open", after, StringComparison.Ordinal);
            Assert.Contains("| one |", after, StringComparison.Ordinal);

            var source = await server.CallAsync("read_text", new() { ["path"] = Source, ["verbose"] = true });

            Assert.DoesNotContain("## Open", source, StringComparison.Ordinal);
            Assert.DoesNotContain("| one |", source, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithToPathAndNoSection_SaysWhatItIsMissing()
    {
        var missing = await server.CallAsync("edit_text", new()
        {
            ["path"] = "notes.md",
            ["toPath"] = "other.md",
        });
        var combined = await server.CallAsync("edit_text", new()
        {
            ["path"] = "notes.md",
            ["toPath"] = "other.md",
            ["oldText"] = "a",
            ["newText"] = "b",
        });

        Assert.Contains("ERROR InvalidArgument", missing, StringComparison.Ordinal);
        Assert.Contains("no section= was passed", missing, StringComparison.Ordinal);

        Assert.Contains("ERROR InvalidArgument", combined, StringComparison.Ordinal);
        Assert.Contains("cannot be combined with newText, oldText or edits", combined, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithToPathNamingTheSameFile_IsRefusedRatherThanDuplicatingTheSection()
    {
        const string Probe = "terse-i285-same.md";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "# Backlog\n\n## Open\n\n| one |\n",
        });

        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["section"] = "## Open",
                ["toPath"] = Probe,
            });

            Assert.Contains("ERROR InvalidArgument", refused, StringComparison.Ordinal);
            Assert.Contains("names the same file as path", refused, StringComparison.Ordinal);

            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Equal(1, after.Split("## Open", StringSplitOptions.None).Length - 1);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithToPathThatIsNotMarkdown_IsRefused()
    {
        var text = await server.CallAsync("edit_text", new()
        {
            ["path"] = "notes.md",
            ["section"] = "## Open",
            ["toPath"] = "appsettings.json",
        });

        Assert.Contains("ERROR InvalidArgument", text, StringComparison.Ordinal);
        Assert.Contains("is not markdown", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithRowAndToPath_MovesThatRowAndRewritesItWithoutSendingItsOldText()
    {
        const string Source = "terse-i289-open.md";
        const string Target = "terse-i289-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Source,
                ["content"] = "# Backlog\n\n## Open\n\n| Finding | Tool | Proposed change |\n|---|---|---|\n| **I900** first | build | do a thing |\n| **I901** second | format | do another |\n",
            },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Target,
                ["content"] = "# Archive\n\n## Closed\n\n| Finding | Tool | Change | Outcome |\n|---|---|---|---|\n| **I899** older | clean | shipped | measured |\n",
            },
        },
        });

        try
        {
            var moved = await server.CallAsync("edit_text", new()
            {
                ["path"] = Source,
                ["row"] = "I900",
                ["toPath"] = Target,
                ["newText"] = "| **I900** first | build | shipped the thing | 1 200 tokens per call |",
            });

            Assert.DoesNotContain("ERROR", moved, StringComparison.Ordinal);
            Assert.Contains("changedLines=", moved, StringComparison.Ordinal);

            var source = await server.CallAsync("read_text", new() { ["path"] = Source, ["verbose"] = true });
            var target = await server.CallAsync("read_text", new() { ["path"] = Target, ["verbose"] = true });

            Assert.DoesNotContain("I900", source, StringComparison.Ordinal);
            Assert.Contains("| **I901** second | format | do another |", source, StringComparison.Ordinal);
            Assert.Contains("| **I899** older | clean | shipped | measured |", target, StringComparison.Ordinal);
            Assert.Contains("| **I900** first | build | shipped the thing | 1 200 tokens per call |", target, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithARowIdentifierThatMatchesNothingOrTooMuch_SaysWhichInsteadOfMovingTheWrongRow()
    {
        const string Source = "terse-i289-miss.md";
        const string Target = "terse-i289-miss-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Source,
                ["content"] = "# Backlog\n\n## Open\n\n| Finding |\n|---|\n| **I910** one |\n| **I911** two |\n",
            },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Target,
                ["content"] = "# Archive\n\n## Closed\n\n| Finding |\n|---|\n| **I800** old |\n",
            },
        },
        });

        try
        {
            var absent = await server.CallAsync("edit_text", new() { ["path"] = Source, ["row"] = "I999", ["toPath"] = Target });
            var many = await server.CallAsync("edit_text", new() { ["path"] = Source, ["row"] = "I91", ["toPath"] = Target });
            var unrouted = await server.CallAsync("edit_text", new() { ["path"] = Source, ["row"] = "I910" });

            Assert.Contains("no markdown table row's first cell contains 'I999'", absent, StringComparison.Ordinal);
            Assert.Contains("matches the first cell of 2 table rows", many, StringComparison.Ordinal);
            Assert.Contains("no toPath= was passed", unrouted, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithRowsAndToPath_MovesEveryRowInOneCall()
    {
        const string Source = "terse-i297-open.md";
        const string Target = "terse-i297-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Source,
                ["content"] = "# Backlog\n\n## Open\n\n| Finding | Tool | Proposed change |\n|---|---|---|\n| **I910** first | build | do a thing |\n| **I911** second | format | do another |\n| **I912** third | clean | do a third |\n",
            },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Target,
                ["content"] = "# Archive\n\n## Closed\n\n| Finding | Tool | Change | Outcome |\n|---|---|---|---|\n| **I909** older | clean | shipped | measured |\n",
            },
        },
        });

        try
        {
            var moved = await server.CallAsync("edit_text", new()
            {
                ["path"] = Source,
                ["toPath"] = Target,
                ["rows"] = new[]
                {
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["row"] = "I910",
                    ["newText"] = "| **I910** first | build | shipped the thing | 3 calls saved |",
                },
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["row"] = "I912" },
            },
            });

            Assert.DoesNotContain("ERROR", moved, StringComparison.Ordinal);

            var source = await server.CallAsync("read_text", new() { ["path"] = Source, ["verbose"] = true });
            var target = await server.CallAsync("read_text", new() { ["path"] = Target, ["verbose"] = true });

            Assert.DoesNotContain("I910", source, StringComparison.Ordinal);
            Assert.DoesNotContain("I912", source, StringComparison.Ordinal);
            Assert.Contains("| **I911** second | format | do another |", source, StringComparison.Ordinal);
            Assert.Contains("| **I909** older | clean | shipped | measured |", target, StringComparison.Ordinal);
            Assert.Contains("| **I910** first | build | shipped the thing | 3 calls saved |", target, StringComparison.Ordinal);
            Assert.Contains("| **I912** third | clean | do a third |", target, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithRowsAndAnIdentifierThatMatchesNothing_MovesNothingAtAll()
    {
        const string Source = "terse-i297b-open.md";
        const string Target = "terse-i297b-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Source,
                ["content"] = "# Backlog\n\n## Open\n\n| Finding | Tool |\n|---|---|\n| **I920** first | build |\n",
            },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Target,
                ["content"] = "# Archive\n\n## Closed\n\n| Finding | Tool |\n|---|---|\n| **I919** older | clean |\n",
            },
        },
        });

        try
        {
            var moved = await server.CallAsync("edit_text", new()
            {
                ["path"] = Source,
                ["toPath"] = Target,
                ["rows"] = new[]
                {
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["row"] = "I920" },
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["row"] = "I999" },
            },
            });

            Assert.Contains("ERROR", moved, StringComparison.Ordinal);
            Assert.Contains("remedy:", moved, StringComparison.Ordinal);

            var source = await server.CallAsync("read_text", new() { ["path"] = Source, ["verbose"] = true });

            Assert.Contains("| **I920** first | build |", source, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForAnAnchorPastedFromADedentedSymbolRead_MatchesAndReindentsTheReplacement()
    {
        const string Probe = "terse-reindent-probe.md";
        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "# Probe\n\n    class A\n    {\n        int V() => 1;\n    }\n",
        });
        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "class A\n{\n    int V() => 1;\n}",
                ["newText"] = "class A\n{\n    int V() => 2;\n}",
            });

            Assert.Contains("re-indenting by 4 column(s)", applied, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("    class A", read, StringComparison.Ordinal);
            Assert.Contains("        int V() => 2;", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_ForAnEmptyDirectory_RemovesIt_AndRefusesANonEmptyOne()
    {
        const string Folder = "terse-stray-folder";
        string[] inside =
        [
            "terse-stray-folder/a.md", "terse-stray-folder/b.md", "terse-stray-folder/c.md",
            "terse-stray-folder/d.md", "terse-stray-folder/e.md",
        ];
        var files = new List<Dictionary<string, object?>>(inside.Length);

        foreach (var path in inside)
            files.Add(new Dictionary<string, object?> { ["path"] = path, ["content"] = "probe\n" });

        await server.CallAsync("write_text", new() { ["files"] = files });
        try
        {
            var refused = await server.CallAsync("write_text", new() { ["path"] = Folder, ["delete"] = true });

            Assert.Contains("is a directory and it is not empty", refused, StringComparison.Ordinal);
            Assert.Contains(inside, path => refused.Contains(Path.GetFileName(path), StringComparison.Ordinal));
            Assert.Contains("and more it did not list", refused, StringComparison.Ordinal);

            foreach (var path in inside)
                await server.CallAsync("write_text", new() { ["path"] = path, ["delete"] = true });

            var removed = await server.CallAsync("write_text", new() { ["path"] = Folder, ["delete"] = true });

            Assert.Contains("deleted", removed, StringComparison.Ordinal);
            Assert.Contains("directory", removed, StringComparison.Ordinal);

            var gone = await server.CallAsync("find_files", new() { ["glob"] = Folder + "/**" });

            Assert.DoesNotContain("a.md", gone, StringComparison.Ordinal);
        }
        finally
        {
            foreach (var path in inside)
                await server.CallAsync("write_text", new() { ["path"] = path, ["delete"] = true });

            await server.CallAsync("write_text", new() { ["path"] = Folder, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_WithDeleteAndRecursive_RemovesTheWholeTree_AndRefusesOneHoldingADocumentThisWorkspaceCompiles()
    {
        const string Tree = "terse-recursive-folder";
        const string Guarded = "src/Fixture.Trading/terse-recursive-probe";
        var files = new List<Dictionary<string, object?>>
    {
        new() { ["path"] = Tree + "/notes.md", ["content"] = "probe\n" },
        new() { ["path"] = Tree + "/nested/deep.md", ["content"] = "probe\n" },
    };

        await server.CallAsync("write_text", new() { ["files"] = files });
        await server.CallAsync("write_text", new() { ["path"] = Guarded + "/Probe.cs", ["content"] = "namespace Fixture.Trading;\n\npublic sealed class TerseRecursiveProbe;\n", ["force"] = true });
        try
        {
            var refused = await server.CallAsync("write_text", new() { ["path"] = Tree, ["delete"] = true });

            Assert.Contains("recursive=true", refused, StringComparison.Ordinal);

            var preview = await server.CallAsync("write_text", new() { ["path"] = Tree, ["delete"] = true, ["recursive"] = true, ["dryRun"] = true });
            var again = await server.CallAsync("write_text", new() { ["path"] = Tree, ["delete"] = true, ["recursive"] = true, ["dryRun"] = true });

            Assert.Contains("dryRun", preview, StringComparison.Ordinal);
            Assert.Contains("files=2", preview, StringComparison.Ordinal);
            Assert.Contains("files=2", again, StringComparison.Ordinal);

            var removed = await server.CallAsync("write_text", new() { ["path"] = Tree, ["delete"] = true, ["recursive"] = true });
            var gone = await server.CallAsync("write_text", new() { ["path"] = Tree, ["delete"] = true, ["recursive"] = true });

            Assert.Contains("deleted", removed, StringComparison.Ordinal);
            Assert.Contains("files=2", removed, StringComparison.Ordinal);
            Assert.Contains("ERROR", gone, StringComparison.Ordinal);

            var held = await server.CallAsync("write_text", new() { ["path"] = Guarded, ["delete"] = true, ["recursive"] = true });

            Assert.Contains("this workspace compiles", held, StringComparison.Ordinal);
            Assert.Contains("Probe.cs", held, StringComparison.Ordinal);
            Assert.Contains("force=true", held, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Tree, ["delete"] = true, ["recursive"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Guarded, ["delete"] = true, ["recursive"] = true, ["force"] = true });
        }
    }

    [Theory]
    [InlineData(".")]
    [InlineData("./")]
    [InlineData("src/..")]
    [InlineData("src/../")]
    [InlineData(".git")]
    public async Task WriteText_WithDeleteAndRecursive_RefusesTheWorkspaceRootAndGitMetadataHoweverItIsSpelled(string path)
    {
        var refused = await server.CallAsync("write_text", new()
        {
            ["path"] = path,
            ["delete"] = true,
            ["recursive"] = true,
            ["force"] = true,
            ["dryRun"] = true,
        });

        Assert.Contains("ERROR", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("directory  files=", refused, StringComparison.Ordinal);
        Assert.True(
            refused.Contains("is the workspace root", StringComparison.Ordinal) || refused.Contains(".git", StringComparison.Ordinal),
            refused);
    }

    [Fact]
    public async Task EditText_WithReplaceAll_ReplacesEveryOccurrenceInOneCall_AndIsRefusedBesideAnOccurrence()
    {
        const string Probe = "terse-replace-all-probe.md";
        const string Before = "# Probe\n\n- keep alpha\n- same line here\n- keep beta\n- same line here\n- keep gamma\n- same line here\n";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Before });
        try
        {
            var refused = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "- same line here", ["newText"] = "- replaced", ["replaceAll"] = true, ["occurrence"] = 2 });

            Assert.Contains("replaceAll=true replaces every occurrence", refused, StringComparison.Ordinal);

            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "- same line here", ["newText"] = "- replaced", ["replaceAll"] = true });

            Assert.Contains("changedLines=3", applied, StringComparison.Ordinal);

            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.DoesNotContain("same line here", after, StringComparison.Ordinal);
            Assert.Equal(3, after.Split("- replaced").Length - 1);
            Assert.Contains("keep alpha", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAReplaceAllListedAfterAnAnchoredEntry_AppliesTheEntriesInTheOrderGiven()
    {
        const string Probe = "terse-batch-order-probe.md";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\n- first: old name\n- old name later\n- old name again\n" });
        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                    new Dictionary<string, object?> { ["oldText"] = "- first: old name", ["newText"] = "- first: kept" },
                    new Dictionary<string, object?> { ["oldText"] = "old name", ["newText"] = "new name", ["replaceAll"] = true },
                },
            });
            var after = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.DoesNotContain("matched 0 times", applied, StringComparison.Ordinal);
            Assert.Contains("- first: kept", after, StringComparison.Ordinal);
            Assert.Contains("- new name later", after, StringComparison.Ordinal);
            Assert.Contains("- new name again", after, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAnOldTextThatStartsWithTheByteOrderMark_MatchesTheFileStartAndKeepsTheMark()
    {
        const string Probe = "terse-bom-anchor-probe.md";
        var full = Path.Combine(TerseServerFixture.FixtureRoot, Probe);

        await File.WriteAllTextAsync(full, "# Probe\n\nbody\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), TestContext.Current.CancellationToken);
        try
        {
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "﻿# Probe", ["newText"] = "﻿# Renamed" });
            var bytes = await File.ReadAllBytesAsync(full, TestContext.Current.CancellationToken);

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Equal([0xEF, 0xBB, 0xBF, (byte)'#'], bytes[..4]);
            Assert.Equal("# Renamed\n\nbody\n", Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
        }
        finally
        {
            File.Delete(full);
        }
    }

    [Fact]
    public async Task WriteText_WithAPerEntryForce_LandsACSharpEntryBesideAMarkdownOneAndNamesEveryUnforcedPath()
    {
        const string Code = "PerEntryForceProbe.cs";
        const string Other = "SecondForceProbe.cs";
        const string Notes = "terse-per-entry-force.md";
        const string Declaration = "namespace Fixture;\n\npublic sealed class PerEntryForceProbe;\n";
        var refused = await server.WriteAsync(new()
        {
            ["files"] = new List<Dictionary<string, object?>>
            {
                new() { ["path"] = Code, ["content"] = Declaration },
                new() { ["path"] = Other, ["content"] = "namespace Fixture;\n\npublic sealed class SecondForceProbe;\n" },
                new() { ["path"] = Notes, ["content"] = "probe\n" },
            },
        });

        Assert.Contains("PerEntryForceProbe.cs", refused, StringComparison.Ordinal);
        Assert.Contains("SecondForceProbe.cs", refused, StringComparison.Ordinal);
        Assert.DoesNotContain("changedLines", refused, StringComparison.Ordinal);

        try
        {
            var applied = await server.WriteNewAsync(new()
            {
                ["files"] = new List<Dictionary<string, object?>>
                {
                    new() { ["path"] = Code, ["content"] = Declaration, ["force"] = true },
                    new() { ["path"] = Notes, ["content"] = "probe\n" },
                },
            });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("PerEntryForceProbe.cs", applied, StringComparison.Ordinal);
            Assert.Contains(Notes, applied, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Code, ["delete"] = true, ["force"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Notes, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForADedentedAnchor_PreservesTheFilesOwnLineEndingsAndByteLength()
    {
        const string Probe = "terse-reindent-endings-probe.md";
        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "# Probe\n\n    class A\n    {\n        int V() => 1;\n    }\n",
        });
        try
        {
            var carriageBefore = await server.CallAsync("search_regex", new() { ["query"] = "\\r$", ["glob"] = Probe, ["countOnly"] = true });
            var bytesBefore = await server.CallAsync("read_text", new() { ["path"] = Probe, ["startLine"] = 1, ["endLine"] = 1, ["bytes"] = true });

            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "class A\n{\n    int V() => 1;\n}",
                ["newText"] = "class A\n{\n    int V() => 2;\n}",
            });

            Assert.Contains("re-indenting by 4 column(s)", applied, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("        int V() => 2;", read, StringComparison.Ordinal);
            Assert.DoesNotContain("int V() => 1;", read, StringComparison.Ordinal);

            var carriageAfter = await server.CallAsync("search_regex", new() { ["query"] = "\\r$", ["glob"] = Probe, ["countOnly"] = true });
            var bytesAfter = await server.CallAsync("read_text", new() { ["path"] = Probe, ["startLine"] = 1, ["endLine"] = 1, ["bytes"] = true });

            Assert.Equal(carriageBefore, carriageAfter);
            Assert.Equal(bytesBefore, bytesAfter);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForADedentedAnchorThatMatchesAtTwoIndents_IsRefusedRatherThanApplied()
    {
        const string Probe = "terse-reindent-ambiguous-probe.md";
        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "# Probe\n\n    class A\n    {\n        int V() => 1;\n    }\n\n        class B\n        {\n            int V() => 1;\n        }\n",
        });
        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["oldText"] = "{\n    int V() => 1;\n}",
                ["newText"] = "{\n    int V() => 2;\n}",
            });

            Assert.Contains("matched 2 times", refused, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.DoesNotContain("=> 2;", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAnAmbiguousRowIdentifier_NamesTheMatchingLinesAndTheIdentifierThatResolves()
    {
        const string Source = "terse-i432-ambiguous.md";
        const string Target = "terse-i432-ambiguous-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
        new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["path"] = Source,
            ["content"] = "# Backlog\n\n## Open\n\n| Finding |\n|---|\n| **I410** first |\n| **I432** cites I410 |\n| **I433** cites I410 too |\n",
        },
        new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["path"] = Target,
            ["content"] = "# Archive\n\n## Closed\n\n| Finding |\n|---|\n| **I800** old |\n",
        },
    },
        });

        try
        {
            var ambiguous = await server.CallAsync("edit_text", new() { ["path"] = Source, ["row"] = "I41", ["toPath"] = Target });

            Assert.Contains("matches the first cell of 3 table rows", ambiguous, StringComparison.Ordinal);
            Assert.Contains("line 7: **I410** first", ambiguous, StringComparison.Ordinal);
            Assert.Contains("line 8: **I432** cites I410", ambiguous, StringComparison.Ordinal);
            Assert.Contains("line 9: **I433** cites I410 too", ambiguous, StringComparison.Ordinal);
            Assert.Contains("pass row=\"**I410**\"", ambiguous, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task TwoBatchEntriesAnchoringOnOneAnchorWithDifferentOccurrences_BothLandInOneCall()
    {
        const string Probe = "terse-batch-occurrence-probe.md";
        const string Other = "terse-batch-occurrence-other.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new object[]
            {
                new Dictionary<string, object> { ["path"] = Probe, ["content"] = "# Probe\n\nshared anchor\n\nshared anchor\n" },
                new Dictionary<string, object> { ["path"] = Other, ["content"] = "# Other\n\nshared anchor\n" },
            },
        });
        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                    new Dictionary<string, object> { ["path"] = Other, ["oldText"] = "shared anchor", ["newText"] = "other only" },
                    new Dictionary<string, object> { ["path"] = Probe, ["oldText"] = "shared anchor", ["newText"] = "first only", ["occurrence"] = 1 },
                    new Dictionary<string, object> { ["path"] = Probe, ["oldText"] = "shared anchor", ["newText"] = "second only", ["occurrence"] = 2 },
                },
            });

            var probe = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });
            var neighbour = await server.CallAsync("read_text", new() { ["path"] = Other, ["verbose"] = true });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.DoesNotContain("shared anchor", probe, StringComparison.Ordinal);
            Assert.Contains("other only", neighbour, StringComparison.Ordinal);
            Assert.True(
                probe.IndexOf("first only", StringComparison.Ordinal) > 0
                && probe.IndexOf("first only", StringComparison.Ordinal) < probe.IndexOf("second only", StringComparison.Ordinal),
                probe);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Other, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAPerEntryForce_LandsACSharpEntryBesideAMarkdownOneInTheSameBatch()
    {
        const string Notes = "terse-i486-notes.md";
        const string Code = "terse-i486-probe.cs";

        await server.CallAsync("write_text", new()
        {
            ["force"] = true,
            ["files"] = new object[]
            {
            new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = Notes, ["content"] = "# Notes\n\nmarker\n" },
            new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = Code, ["content"] = "public sealed class TerseProbe\n{\n    public int Marker => 1;\n}\n" },
            },
        });

        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = Notes, ["oldText"] = "marker", ["newText"] = "MARKER" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = Code, ["oldText"] = "Marker => 1", ["newText"] = "Marker => 2" },
                },
            });

            Assert.Contains("REFUSED", refused, StringComparison.Ordinal);

            var applied = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = Notes, ["oldText"] = "MARKER", ["newText"] = "marker" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = Code, ["oldText"] = "Marker => 1", ["newText"] = "Marker => 2", ["force"] = true },
                },
            });

            Assert.DoesNotContain("REFUSED", applied, StringComparison.Ordinal);
            Assert.Contains(Code, applied, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Code, ["verbose"] = true });

            Assert.Contains("Marker => 2", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Code, ["delete"] = true, ["force"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Notes, ["delete"] = true });
        }
    }

    [Fact]
    public async Task TwoBatchEntriesNamingOneFileTwoWays_AreOneWriteAndShareTheOriginalOrdinals()
    {
        const string Probe = "terse-i490-probe.md";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\nshared anchor\n\nshared anchor\n" });

        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["edits"] = new object[]
                {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = Probe, ["oldText"] = "shared anchor", ["newText"] = "first only", ["occurrence"] = 1 },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["path"] = "./" + Probe, ["oldText"] = "shared anchor", ["newText"] = "second only", ["occurrence"] = 2 },
                },
            });

            var text = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("edits=2/2", applied, StringComparison.Ordinal);
            Assert.DoesNotContain("shared anchor", text, StringComparison.Ordinal);
            Assert.True(
                text.IndexOf("first only", StringComparison.Ordinal) > 0
                && text.IndexOf("first only", StringComparison.Ordinal) < text.IndexOf("second only", StringComparison.Ordinal),
                text);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task TwoBatchEntriesAddressingOneSectionHeading_AreRefusedOnlyWhenTheFirstMovesTheOrdinals()
    {
        const string Probe = "terse-i491-probe.md";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "# Probe\n\n### Added\n\nalpha\n\n## Later\n\n### Added\n\nbeta\n",
        });

        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["section"] = "### Added", ["occurrence"] = 1, ["newText"] = "gone\n" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["section"] = "### Added", ["occurrence"] = 2, ["newText"] = "### Added\n\ngamma\n" },
                },
            });

            Assert.Contains("edits[0] and edits[1] address the same section heading", refused, StringComparison.Ordinal);
            Assert.Contains("the ordinals move under it", refused, StringComparison.Ordinal);

            var legal = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["section"] = "### Added", ["occurrence"] = 1, ["place"] = "append", ["newText"] = "one\n" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["section"] = "### Added", ["occurrence"] = 2, ["place"] = "append", ["newText"] = "two\n" },
                },
            });

            Assert.DoesNotContain("ERROR", legal, StringComparison.Ordinal);
            Assert.Contains("edits=2/2", legal, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("one", read, StringComparison.Ordinal);
            Assert.Contains("two", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task TwoBatchEntriesAddressingOneSectionHeading_CountHeadingsTheWayTheSectionEngineDoes()
    {
        const string Probe = "terse-i491-fence.md";

        await server.CallAsync("write_text", new()
        {
            ["path"] = Probe,
            ["content"] = "# Probe\n\n### Added\n\nalpha\n\n## Later\n\n### Added\n\nbeta\n",
        });

        try
        {
            var fenced = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["section"] = "### Added", ["occurrence"] = 1, ["newText"] = "prose\n```sh\n# build it\n```\n" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["section"] = "### Added", ["occurrence"] = 2, ["newText"] = "### Added\n\ngamma\n" },
                },
            });

            var legal = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                new Dictionary<string, object>(StringComparer.Ordinal) { ["section"] = "### Added", ["occurrence"] = 1, ["newText"] = "### Added\n\n```sh\n# build it\n```\n" },
                new Dictionary<string, object>(StringComparer.Ordinal) { ["section"] = "### Added", ["occurrence"] = 2, ["newText"] = "### Added\n\ngamma\n" },
                },
            });

            Assert.Contains("address the same section heading", fenced, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", legal, StringComparison.Ordinal);
            Assert.Contains("edits=2/2", legal, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithRowsToPathAndEditsForOtherFiles_LandsTheMoveAndTheEditsInOneCall()
    {
        const string Source = "terse-i533-open.md";
        const string Target = "terse-i533-archive.md";
        const string Beside = "terse-i533-changelog.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Source,
                ["content"] = "# Backlog\n\n## Open\n\n| Finding | Tool |\n|---|---|\n| **I930** first | build |\n| **I931** second | format |\n",
            },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Target,
                ["content"] = "# Archive\n\n## Closed\n\n| Finding | Tool |\n|---|---|\n| **I929** older | clean |\n",
            },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Beside,
                ["content"] = "# Changelog\n\n## Unreleased\n\n- nothing yet\n",
            },
        },
        });

        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Source,
                ["toPath"] = Target,
                ["rows"] = new[]
                {
                new Dictionary<string, object?>(StringComparer.Ordinal) { ["row"] = "I930" },
            },
                ["edits"] = new[]
                {
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["path"] = Beside,
                    ["oldText"] = "- nothing yet",
                    ["newText"] = "- closed I930",
                },
            },
            });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);

            var source = await server.CallAsync("read_text", new() { ["path"] = Source, ["verbose"] = true });
            var target = await server.CallAsync("read_text", new() { ["path"] = Target, ["verbose"] = true });
            var beside = await server.CallAsync("read_text", new() { ["path"] = Beside, ["verbose"] = true });

            Assert.DoesNotContain("I930", source, StringComparison.Ordinal);
            Assert.Contains("| **I930** first | build |", target, StringComparison.Ordinal);
            Assert.Contains("- closed I930", beside, StringComparison.Ordinal);
            Assert.DoesNotContain("- nothing yet", beside, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Beside, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithRowsAndAnEditsEntryTargetingAMovedFile_IsRefusedBeforeAnythingIsWritten()
    {
        const string Source = "terse-i533b-open.md";
        const string Target = "terse-i533b-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Source,
                ["content"] = "# Backlog\n\n## Open\n\n| Finding | Tool |\n|---|---|\n| **I940** first | build |\n",
            },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Target,
                ["content"] = "# Archive\n\n## Closed\n\n| Finding | Tool |\n|---|---|\n| **I939** older | clean |\n",
            },
        },
        });

        try
        {
            var inside = await server.CallAsync("edit_text", new()
            {
                ["path"] = Source,
                ["toPath"] = Target,
                ["rows"] = new[] { new Dictionary<string, object?>(StringComparer.Ordinal) { ["row"] = "I940" } },
                ["edits"] = new[]
                {
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["path"] = Target,
                    ["oldText"] = "# Archive",
                    ["newText"] = "# The Archive",
                },
            },
            });

            var pathless = await server.CallAsync("edit_text", new()
            {
                ["path"] = Source,
                ["toPath"] = Target,
                ["rows"] = new[] { new Dictionary<string, object?>(StringComparer.Ordinal) { ["row"] = "I940" } },
                ["edits"] = new[]
                {
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["oldText"] = "# Archive",
                    ["newText"] = "# The Archive",
                },
            },
            });

            Assert.StartsWith("ERROR", inside, StringComparison.Ordinal);
            Assert.Contains("remedy:", inside, StringComparison.Ordinal);
            Assert.StartsWith("ERROR", pathless, StringComparison.Ordinal);
            Assert.Contains("remedy:", pathless, StringComparison.Ordinal);

            var source = await server.CallAsync("read_text", new() { ["path"] = Source, ["verbose"] = true });
            var target = await server.CallAsync("read_text", new() { ["path"] = Target, ["verbose"] = true });

            Assert.Contains("| **I940** first | build |", source, StringComparison.Ordinal);
            Assert.Contains("# Archive", target, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithRowsAndMoreSideEditsThanTheCap_IsRefusedNamingTheCap()
    {
        var refused = await server.CallAsync("edit_text", new()
        {
            ["path"] = "terse-i533c-open.md",
            ["toPath"] = "terse-i533c-archive.md",
            ["rows"] = new[] { new Dictionary<string, object?>(StringComparer.Ordinal) { ["row"] = "I950" } },
            ["edits"] = Enumerable.Range(0, 26)
                .Select(index => new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["path"] = string.Create(CultureInfo.InvariantCulture, $"terse-i533c-{index}.md"),
                    ["oldText"] = "x",
                    ["newText"] = "y",
                })
                .ToArray(),
        });

        Assert.StartsWith("ERROR InvalidArgument", refused, StringComparison.Ordinal);
        Assert.Contains("at most 25", refused, StringComparison.Ordinal);
        Assert.Contains("remedy:", refused, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReplaceSymbolBody_TakesDeclarationAsAnAliasForBody()
    {
        var aliased = await server.CallAsync("replace_symbol_body", new()
        {
            ["symbolId"] = "OrderService.Submit",
            ["declaration"] = "return order.Volume > 2 && repository.Submit(order);",
            ["dryRun"] = true,
        });

        Assert.DoesNotContain("ERROR", aliased, StringComparison.Ordinal);
        Assert.Contains("order.Volume > 2", aliased, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwoBatchEntriesNamingTheSameOccurrenceOfOneAnchor_AreStillRefusedBeforeAnythingIsWritten()
    {
        const string Probe = "terse-same-occurrence-probe.md";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\nfoo\n\nfoo\n\nfoo\n" });

        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                new Dictionary<string, object> { ["oldText"] = "foo", ["newText"] = "ALPHA", ["occurrence"] = 2 },
                new Dictionary<string, object> { ["oldText"] = "foo", ["newText"] = "BRAVO", ["occurrence"] = 2 },
                },
            });

            var untouched = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("ERROR InvalidArgument", refused, StringComparison.Ordinal);
            Assert.Contains("occurrence=2 and occurrence=2", refused, StringComparison.Ordinal);
            Assert.DoesNotContain("ALPHA", untouched, StringComparison.Ordinal);
            Assert.DoesNotContain("BRAVO", untouched, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(0, 0)]
    public async Task TwoBatchEntriesWhoseOrdinalsNormalizeToTheSameOccurrence_AreRefusedBeforeAnythingIsWritten(int first, int second)
    {
        const string Probe = "terse-normalized-occurrence-probe.md";

        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\nfoo\n" });

        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                new Dictionary<string, object> { ["oldText"] = "foo", ["newText"] = "ALPHA", ["occurrence"] = first },
                new Dictionary<string, object> { ["oldText"] = "foo", ["newText"] = "BRAVO", ["occurrence"] = second },
                },
            });

            var untouched = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("ERROR InvalidArgument", refused, StringComparison.Ordinal);
            Assert.DoesNotContain("ALPHA", untouched, StringComparison.Ordinal);
            Assert.DoesNotContain("BRAVO", untouched, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithARowIdentifierThatLeadsOneFirstCellAndIsCitedInAnother_MovesTheRowItLeads()
    {
        const string Source = "terse-i649-leading.md";
        const string Target = "terse-i649-leading-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Source,
                ["content"] = "# Backlog\n\n## Open\n\n| Finding |\n|---|\n| **I410** first |\n| **I432** cites I410 |\n",
            },
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Target,
                ["content"] = "# Archive\n\n## Closed\n\n| Finding |\n|---|\n| **I800** old |\n",
            },
        },
        });

        try
        {
            var moved = await server.CallAsync("edit_text", new() { ["path"] = Source, ["row"] = "I410", ["toPath"] = Target });
            var source = await server.CallAsync("read_text", new() { ["path"] = Source });
            var target = await server.CallAsync("read_text", new() { ["path"] = Target });

            Assert.DoesNotContain("ERROR", moved, StringComparison.Ordinal);
            Assert.DoesNotContain("**I410** first", source, StringComparison.Ordinal);
            Assert.Contains("**I432** cites I410", source, StringComparison.Ordinal);
            Assert.Contains("| **I410** first |", target, StringComparison.Ordinal);
            Assert.DoesNotContain("**I432**", target, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForAnAnchorWithoutTheFilesBlankLines_AppliesTheOnlyLooseMatchAndReindents()
    {
        const string Probe = "terse-loose-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\n    void A()\n    {\n        var x = 1;\n\n        return;\n    }\n" });
        try
        {
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "var x = 1;\nreturn;", ["newText"] = "var x = 2;\nreturn;" });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("matched ignoring indentation and blank lines", applied, StringComparison.Ordinal);
            Assert.Contains("re-indented by 8 column(s)", applied, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("        var x = 2;", read, StringComparison.Ordinal);
            Assert.Contains("        return;", read, StringComparison.Ordinal);
            Assert.DoesNotContain("var x = 1;", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForAnAnchorStartingInsideTheIndentation_ReindentsTheInsertedLineToTheFileDepth()
    {
        const string Probe = "terse-interior-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\n    void A()\n    {\n        Foo();\n    }\n" });
        try
        {
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "    Foo();\n", ["newText"] = "    Foo();\n    Bar();\n" });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("started inside the indentation of line 5 (the file indents it 8 column(s), oldText 4)", applied, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("        Foo();", read, StringComparison.Ordinal);
            Assert.Contains("        Bar();", read, StringComparison.Ordinal);
            Assert.DoesNotContain("     Bar();", read.Replace("        Bar();", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task WriteText_WithAFilesEntryCarryingOnlyAPath_NamesTheSingleFileRestoreItCannotTake()
    {
        var text = await server.CallAsync("write_text", new()
        {
            ["files"] = new[] { new Dictionary<string, object?> { ["path"] = "src/Fixture.Trading/OrderService.cs" } },
            ["dryRun"] = true,
        });

        Assert.Contains("'files' entry 1 carries no content", text, StringComparison.Ordinal);
        Assert.Contains("files= takes no ref=", text, StringComparison.Ordinal);
        Assert.Contains("write_text path=\"src/Fixture.Trading/OrderService.cs\" ref=HEAD", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_ForAnAnchorMatchingTwiceIgnoringIndentation_IsRefusedNamingTheCount()
    {
        const string Probe = "terse-loose-twice-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\n    a();\n\n    b();\n    c();\n\n    a();\n\n    b();\n" });
        try
        {
            var refused = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "a();\nb();", ["newText"] = "z();" });

            Assert.StartsWith("ERROR InvalidArgument", refused, StringComparison.Ordinal);
            Assert.Contains("oldText matched 2 times ignoring indentation and blank lines", refused, StringComparison.Ordinal);

            var picked = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "a();\nb();", ["newText"] = "z();", ["occurrence"] = 2 });
            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.DoesNotContain("ERROR", picked, StringComparison.Ordinal);
            Assert.Contains("    z();", read, StringComparison.Ordinal);
            Assert.Contains("    a();", read, StringComparison.Ordinal);
            Assert.Contains("    c();", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForANewTextAtTheDedentedAnchorsOwnDepth_ReindentsItToTheFile()
    {
        const string Probe = "terse-reindent-depth-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\n    class A\n    {\n        int V() => 1;\n        int W() => 1;\n    }\n" });
        try
        {
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "    int V() => 1;\n    int W() => 1;", ["newText"] = "    int V() => 2;\n    int W() => 2;" });

            Assert.Contains("re-indenting by 4 column(s)", applied, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("        int V() => 2;", read, StringComparison.Ordinal);
            Assert.Contains("        int W() => 2;", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_OnTheShippedSkillPath_EndsItsSuccessLineWithTheBudget()
    {
        const string Probe = "TerseSharp.Server/Assets/SKILL.md";
        const string Other = "terse-budget-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Skill\n\nalpha\n" });
        await server.CallAsync("write_text", new() { ["path"] = Other, ["content"] = "# Skill\n\nalpha\n" });
        try
        {
            var used = TerseSharp.Core.SkillBudget.Used("# Skill\n\nbeta\n");
            var budget = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"  budget={TerseSharp.Core.SkillBudget.Tokens} used={used} left={TerseSharp.Core.SkillBudget.Tokens - used}");

            var previewed = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "alpha", ["newText"] = "beta", ["dryRun"] = true });
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "alpha", ["newText"] = "beta" });
            var elsewhere = await server.CallAsync("edit_text", new() { ["path"] = Other, ["oldText"] = "alpha", ["newText"] = "beta" });

            var line = applied.Split('\n').Single(l => l.Contains("budget=", StringComparison.Ordinal)).TrimEnd('\r');

            Assert.StartsWith("SKILL.md  changedLines=", line, StringComparison.Ordinal);
            Assert.EndsWith(budget, line, StringComparison.Ordinal);
            Assert.Contains(budget, previewed, StringComparison.Ordinal);
            Assert.DoesNotContain("budget=", elsewhere, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = "TerseSharp.Server/Assets", ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = "TerseSharp.Server", ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Other, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_OnTheShippedSkillOverItsBudget_NamesTheLongestBlocksOfTheTouchedSectionAsCutCandidates()
    {
        const string Probe = "TerseSharp.Server/Assets/SKILL.md";
        var content = "# Skill\n\n" + new string('x', TerseSharp.Core.SkillBudget.Tokens * 4) + "\n\n## Rules\n\nshort\n\n" + new string('y', 400) + "\n\n- item " + new string('z', 200) + "\n\n| a | " + new string('w', 40) + " |\n";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = content });
        try
        {
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "short", ["newText"] = "shorter" });

            Assert.Contains("\ncut candidates: L9-9 ~100 tok, L11-11 ~52 tok, L13-13 ~12 tok", applied.ReplaceLineEndings("\n"), StringComparison.Ordinal);
            Assert.DoesNotContain("L3-3", applied, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = "TerseSharp.Server/Assets", ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = "TerseSharp.Server", ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForAnEditsBatchOfDedentedAnchorsThatStartOrEndMidLine_AppliesEveryEntryReindented()
    {
        const string Probe = "terse-midline-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\n    void A()\n    {\n        if (x)\n        {\n            y();\n        }\n        return Call(a,\n            b) + 1;\n    }\n" });
        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                    new Dictionary<string, object?> { ["oldText"] = "if (x)\n    {\n        y();\n    }", ["newText"] = "if (z)\n    {\n        w();\n    }" },
                    new Dictionary<string, object?> { ["oldText"] = "return Call(a,\n    b)", ["newText"] = "return Call(c,\n    d)" },
                },
            });

            Assert.DoesNotContain("FAILED", applied, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("        if (z)", read, StringComparison.Ordinal);
            Assert.Contains("            w();", read, StringComparison.Ordinal);
            Assert.Contains("        return Call(c,", read, StringComparison.Ordinal);
            Assert.Contains("            d) + 1;", read, StringComparison.Ordinal);
            Assert.DoesNotContain("y();", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForcedOnAToolDescriptionOutsideTheRunningServer_EndsItsSuccessLineWithAHeuristicEstimateAndNoCap()
    {
        const string Probe = "src/Fixture.Trading/TerseSchemaProbe.cs";
        const string Trailer = "  schema fake_tool=26 tokens HEURISTIC";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = SchemaProbe("abc"), ["force"] = true });
        try
        {
            var previewed = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "\"abc\"", ["newText"] = "\"abcd\"", ["force"] = true, ["dryRun"] = true });
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "\"abc\"", ["newText"] = "\"abcd\"", ["force"] = true });
            var elsewhere = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "=> ignored;", ["newText"] = "=> ignored + \"!\";", ["force"] = true });

            var line = applied.Split('\n').Single(l => l.Contains("changedLines=", StringComparison.Ordinal)).TrimEnd('\r');

            Assert.EndsWith("TerseSchemaProbe.cs  changedLines=1" + Trailer, line, StringComparison.Ordinal);
            Assert.Contains("changedLines=1" + Trailer, previewed, StringComparison.Ordinal);
            Assert.Contains("TerseSchemaProbe.cs  changedLines=1", elsewhere, StringComparison.Ordinal);
            Assert.DoesNotContain("schema ", elsewhere, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    private static string SchemaProbe(string description) => $$"""
    namespace Fixture.Trading.SchemaProbe;

    public sealed class McpServerToolAttribute : System.Attribute { public string Name { get; set; } = ""; }

    public sealed class DescriptionAttribute(string text) : System.Attribute { public string Text { get; } = text; }

    public sealed class ProbeTools
    {
        [McpServerTool(Name = "fake_tool")]
        [Description("{{description}}")]
        public string Fake([Description("xy")] string workspace = "") => workspace;

        public string NotATool(string ignored) => ignored;
    }
    """;

    [Fact]
    public async Task ReplaceSymbol_WithAllowErrorsOnAToolDescription_StaysTheCheapDiffWithNoSchemaEstimate()
    {
        const string Probe = "src/Fixture.Trading/TerseSchemaRawProbe.cs";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = SchemaProbe("abc").Replace("SchemaProbe;", "SchemaRawProbe;", StringComparison.Ordinal), ["force"] = true });
        try
        {
            var raw = await server.CallAsync("replace_symbol", new()
            {
                ["symbolId"] = "Fixture.Trading.SchemaRawProbe.ProbeTools.Fake",
                ["declaration"] = "[McpServerTool(Name = \"fake_tool\")]\n[Description(\"abcd\")]\npublic string Fake([Description(\"xy\")] string workspace = \"\") => workspace;",
                ["allowErrors"] = true,
                ["dryRun"] = true,
            });

            Assert.Contains("abcd", raw, StringComparison.Ordinal);
            Assert.DoesNotContain("schema ", raw, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task WriteText_ForABatchOfNewCSharpFilesWithoutForce_HoldsTheBatchSoTheRetryIsTheTokenPlusForce()
    {
        const string First = "HeldForceProbe.cs";
        const string Second = "HeldForceProbeTwo.cs";
        var refused = await server.CallAsync("write_text", new()
        {
            ["files"] = new List<Dictionary<string, object?>>
            {
                new() { ["path"] = First, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class HeldForceProbe;\n" },
                new() { ["path"] = Second, ["content"] = "namespace Fixture.Trading;\n\npublic sealed class HeldForceProbeTwo;\n" },
            },
        });

        try
        {
            var last = refused.TrimEnd().Split('\n')[^1];

            Assert.StartsWith("ERROR InvalidArgument", refused, StringComparison.Ordinal);
            Assert.StartsWith("retryWith=r", last, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(TerseServerFixture.FixtureRoot, First)));

            var applied = await server.CallAsync("write_text", new() { ["retryWith"] = last["retryWith=".Length..], ["force"] = true });

            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.Contains("public sealed class HeldForceProbe;", await File.ReadAllTextAsync(Path.Combine(TerseServerFixture.FixtureRoot, First), TestContext.Current.CancellationToken), StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(TerseServerFixture.FixtureRoot, Second)));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = First, ["delete"] = true, ["force"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Second, ["delete"] = true, ["force"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithRowsToPathAndAnEditsEntryOnTheSourceFile_AppliesItToTheTextTheMoveLeavesInOneWrite()
    {
        const string Source = "terse-i821-open.md";
        const string Target = "terse-i821-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["path"] = Source,
                    ["content"] = "# Backlog\n\n## Open\n\n| Finding | Tool |\n|---|---|\n| **I960** first | build |\n| **I961** second | clean |\n",
                },
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["path"] = Target,
                    ["content"] = "# Archive\n\n## Closed\n\n| Finding | Tool |\n|---|---|\n| **I959** older | clean |\n",
                },
            },
        });

        try
        {
            var arguments = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["path"] = Source,
                ["toPath"] = Target,
                ["rows"] = new[] { new Dictionary<string, object?>(StringComparer.Ordinal) { ["row"] = "I960" } },
                ["edits"] = new[]
                {
                    new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["path"] = Source,
                        ["oldText"] = "| **I961** second | clean |",
                        ["newText"] = "| **I961** second, widened | clean |",
                    },
                },
                ["dryRun"] = true,
                ["verbose"] = true,
            };
            var preview = await server.CallAsync("edit_text", arguments);
            var untouched = await server.CallAsync("read_text", new() { ["path"] = Source, ["verbose"] = true });
            arguments["dryRun"] = false;
            arguments["verbose"] = false;
            var applied = await server.CallAsync("edit_text", arguments);
            var source = await server.CallAsync("read_text", new() { ["path"] = Source, ["verbose"] = true });
            var target = await server.CallAsync("read_text", new() { ["path"] = Target, ["verbose"] = true });

            Assert.DoesNotContain("ERROR", preview, StringComparison.Ordinal);
            Assert.Contains("+| **I961** second, widened | clean |", preview, StringComparison.Ordinal);
            Assert.Contains("| **I960** first | build |", untouched, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);
            Assert.DoesNotContain("I960", source, StringComparison.Ordinal);
            Assert.Contains("| **I961** second, widened | clean |", source, StringComparison.Ordinal);
            Assert.Contains("| **I960** first | build |", target, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithRowsToPathAndASourceEditsEntryAnchoredOnTheMovedRow_IsRefusedAndMovesNothing()
    {
        const string Source = "terse-i821b-open.md";
        const string Target = "terse-i821b-archive.md";

        await server.CallAsync("write_text", new()
        {
            ["files"] = new[]
            {
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["path"] = Source,
                    ["content"] = "# Backlog\n\n## Open\n\n| Finding | Tool |\n|---|---|\n| **I962** first | build |\n| **I963** second | clean |\n",
                },
                new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["path"] = Target,
                    ["content"] = "# Archive\n\n## Closed\n\n| Finding | Tool |\n|---|---|\n| **I958** older | clean |\n",
                },
            },
        });

        try
        {
            var refused = await server.CallAsync("edit_text", new()
            {
                ["path"] = Source,
                ["toPath"] = Target,
                ["rows"] = new[] { new Dictionary<string, object?>(StringComparer.Ordinal) { ["row"] = "I962" } },
                ["edits"] = new[]
                {
                    new Dictionary<string, object?>(StringComparer.Ordinal)
                    {
                        ["path"] = Source,
                        ["oldText"] = "| **I962** first | build |",
                        ["newText"] = "| **I962** first, edited | build |",
                    },
                },
            });
            var source = await server.CallAsync("read_text", new() { ["path"] = Source, ["verbose"] = true });
            var target = await server.CallAsync("read_text", new() { ["path"] = Target, ["verbose"] = true });

            Assert.StartsWith("ERROR", refused, StringComparison.Ordinal);
            Assert.Contains("row move removes", refused, StringComparison.Ordinal);
            Assert.Contains("remedy:", refused, StringComparison.Ordinal);
            Assert.Contains("| **I962** first | build |", source, StringComparison.Ordinal);
            Assert.DoesNotContain("I962", target, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Source, ["delete"] = true });
            await server.CallAsync("write_text", new() { ["path"] = Target, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForAnchorsDeeperThanTheFileOrWithADeeperFirstLine_AppliesEachReindentedByItsOwnShift()
    {
        const string Probe = "terse-shifted-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# Probe\n\n    void A()\n    {\n        var a = 1;\n        var b = 2;\n    }\n\n    void B()\n    {\n        var c = 3;\n        var d = 4;\n    }\n" });
        try
        {
            var applied = await server.CallAsync("edit_text", new()
            {
                ["path"] = Probe,
                ["edits"] = new object[]
                {
                    new Dictionary<string, object?> { ["oldText"] = "            var a = 1;\n    var b = 2;", ["newText"] = "            var a = 10;\n    var b = 20;" },
                    new Dictionary<string, object?> { ["oldText"] = "            var c = 3;\n            var d = 4;", ["newText"] = "            var c = 30;\n            var d = 40;" },
                },
            });

            Assert.DoesNotContain("FAILED", applied, StringComparison.Ordinal);
            Assert.DoesNotContain("ERROR", applied, StringComparison.Ordinal);

            var written = await File.ReadAllTextAsync(Path.Combine(TerseServerFixture.FixtureRoot, Probe), TestContext.Current.CancellationToken);

            Assert.Equal(
                "# Probe\n\n    void A()\n    {\n        var a = 10;\n        var b = 20;\n    }\n\n    void B()\n    {\n        var c = 30;\n        var d = 40;\n    }\n",
                written.ReplaceLineEndings("\n"));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_ForADedentedAnchorWhoseFirstLineIsTheTailOfALongerKey_RewritesNothing()
    {
        const string Probe = "terse-identifier-suffix-probe.md";
        const string Content = "# Probe\n\n  foo_enabled: true\n  bar: 1\n";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = Content });
        try
        {
            var refused = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "enabled: true\nbar: 1", ["newText"] = "enabled: false\nbar: 2" });

            Assert.Contains("ERROR", refused, StringComparison.Ordinal);

            var read = await server.CallAsync("read_text", new() { ["path"] = Probe, ["verbose"] = true });

            Assert.Contains("foo_enabled: true", read, StringComparison.Ordinal);
            Assert.Contains("bar: 1", read, StringComparison.Ordinal);
            Assert.DoesNotContain("foo_enabled: false", read, StringComparison.Ordinal);
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    private static Dictionary<string, object?> Entry(string oldText, string newText, int occurrence = 0) => new(StringComparer.Ordinal) { ["oldText"] = oldText, ["newText"] = newText, ["occurrence"] = occurrence };

    private static async Task<string> OnDiskAsync(string probe) =>
        (await File.ReadAllTextAsync(Path.Combine(TerseServerFixture.FixtureRoot, probe), TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");

    private static string TokenOf(string answer)
    {
        var last = answer.Split('\n')[^1].TrimEnd('\r');

        Assert.StartsWith("retryWith=r", last, StringComparison.Ordinal);

        return last["retryWith=".Length..];
    }

    [Fact]
    public async Task EditText_WithAFailedEntry_HoldsItAndTheTokenWithACorrectedOldTextLandsOnlyThatEntry()
    {
        const string Probe = "terse-held-entry-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "alpha\nbeta\n" });
        try
        {
            var applied = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = new object[] { Entry("alpha", "alpha alpha"), Entry("betta", "BETA") } });
            var replayed = await server.CallAsync("edit_text", new() { ["retryWith"] = TokenOf(applied), ["oldText"] = "beta" });

            Assert.Contains("FAILED edit 2", applied, StringComparison.Ordinal);
            Assert.Contains("held the FAILED edit", applied, StringComparison.Ordinal);
            Assert.Contains("edits=1/1", replayed, StringComparison.Ordinal);
            Assert.DoesNotContain("retryWith=", replayed, StringComparison.Ordinal);
            Assert.Equal("alpha alpha\nBETA\n", await OnDiskAsync(Probe));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithTwoFailedEntries_TakesTheCorrectionsInOrderAndRefusesATopLevelOne()
    {
        const string Probe = "terse-held-entries-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "alpha\nbeta\ngamma\n" });
        try
        {
            var token = TokenOf(await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = new object[] { Entry("alfa", "ONE"), Entry("beta", "TWO"), Entry("gama", "THREE") } }));
            var refused = await server.CallAsync("edit_text", new() { ["retryWith"] = token, ["oldText"] = "alpha" });
            var replayed = await server.CallAsync("edit_text", new() { ["retryWith"] = token, ["edits"] = new object[] { new Dictionary<string, object?> { ["oldText"] = "alpha" }, new Dictionary<string, object?> { ["oldText"] = "gamma" } } });

            Assert.Contains("the token holds 2 edit(s), so a top-level correction does not say which one it corrects", refused, StringComparison.Ordinal);
            Assert.Contains("remedy:", refused, StringComparison.Ordinal);
            Assert.Contains("edits=2/2", replayed, StringComparison.Ordinal);
            Assert.Equal("ONE\nTWO\nTHREE\n", await OnDiskAsync(Probe));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WhenOneEntryMisses_StillCountsTheOthersOccurrencesOnTheOriginalText()
    {
        const string Probe = "terse-ordinal-miss-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "row\nrow\nrow\n" });
        try
        {
            await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = new object[] { Entry("row", "ONE", 1), Entry("row", "TWO", 2), Entry("nowhere", "x") } });

            Assert.Equal("ONE\nTWO\nrow\n", await OnDiskAsync(Probe));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAnElidedMiddle_ReplacesThroughTheNextMatchAndSaysHowManyLines()
    {
        const string Probe = "terse-elided-probe.md";
        await File.WriteAllTextAsync(Path.Combine(TerseServerFixture.FixtureRoot, Probe), "start\r\nfirst\r\ntwo\r\nthree\r\nlast\r\nend\r\n", TestContext.Current.CancellationToken);
        try
        {
            var edited = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "first\n...\nlast", ["newText"] = "one\nline" });
            var missed = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "start\n...\nnowhere", ["newText"] = "x" });

            Assert.Contains("4 lines replaced, 2-5", edited, StringComparison.Ordinal);
            Assert.DoesNotContain("-three", edited, StringComparison.Ordinal);
            Assert.Contains("the text above the ... line is at line 1", missed, StringComparison.Ordinal);
            Assert.Equal("start\r\none\r\nline\r\nend\r\n", await File.ReadAllTextAsync(Path.Combine(TerseServerFixture.FixtureRoot, Probe), TestContext.Current.CancellationToken));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAnElidedMiddleThatFitsTwoSpans_IsRefusedNamingBothAndOccurrencePicksOne()
    {
        const string Probe = "terse-elided-twice-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "head\na\ntail\nhead\nb\ntail\n" });
        try
        {
            var refused = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "head\n...\ntail", ["newText"] = "x" });
            var every = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "head\n...\ntail", ["newText"] = "x", ["replaceAll"] = true });
            var picked = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = new object[] { Entry("head\n...\ntail", "ONE", 1), Entry("head\n...\ntail", "TWO", 2) } });

            Assert.Contains("occurrence=1  lines 1-3", refused, StringComparison.Ordinal);
            Assert.Contains("occurrence=2  lines 4-6", refused, StringComparison.Ordinal);
            Assert.Contains("replaceAll=true cannot take an oldText whose ... line stands for other lines", every, StringComparison.Ordinal);
            Assert.Contains("edits=2/2", picked, StringComparison.Ordinal);
            Assert.Equal("ONE\nTWO\n", await OnDiskAsync(Probe));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithAnElidedMiddleOnACompiledFile_GoesThroughTheCompileGate()
    {
        var edited = await server.CallAsync("edit_text", new()
        {
            ["path"] = "src/Fixture.Trading/OrderService.cs",
            ["oldText"] = "namespace Fixture.Trading;\n...\npublic sealed class OrderService",
            ["newText"] = "namespace Fixture.Trading;\n\npublic sealed class OrderServiceRenamed",
            ["dryRun"] = true,
        });

        Assert.Contains("lines replaced", edited, StringComparison.Ordinal);
        Assert.Contains("would be rolled back", edited, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EditText_WithAnEntryInsideAnotherEntrysElidedSpan_FailsOneInsteadOfReportingBothApplied()
    {
        const string Probe = "terse-elided-overlap-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "start\na\nend\nkeep\nend\n" });
        try
        {
            var text = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = new object[] { Entry("start\n...\nend", "X"), Entry("a\nend", "b\nfin") } });

            Assert.Contains("edits=1/2", text, StringComparison.Ordinal);
            Assert.Contains("FAILED edit 1", text, StringComparison.Ordinal);
            Assert.Equal("start\nb\nfin\nkeep\nend\n", await OnDiskAsync(Probe));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_WithASectionEntryInsideAnotherEntrysElidedSpan_FailsTheElidedOneInsteadOfSwallowingTheSection()
    {
        const string Probe = "terse-elided-section-probe.md";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "# T\n## A\na\nend\n## B\nkeep\n" });
        try
        {
            var section = new Dictionary<string, object?> { ["section"] = "## A", ["place"] = "prepend", ["newText"] = "added" };
            var text = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["edits"] = new object[] { section, Entry("## A\n...\nend", "X") } });

            Assert.Contains("edits=1/2", text, StringComparison.Ordinal);
            Assert.Contains("FAILED edit 2", text, StringComparison.Ordinal);
            Assert.Equal("# T\n## A\nadded\na\nend\n## B\nkeep\n", await OnDiskAsync(Probe));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }

    [Theory]
    [InlineData("terse-literal-ellipsis-probe.py", false)]
    [InlineData("terse-literal-ellipsis-probe.yaml", true)]
    public async Task EditText_InAPythonOrYamlFile_TakesALoneEllipsisAsContentAndRefusesAStaleStubAnchor(string probe, bool batched)
    {
        const string Content = "def f():\n    return 1\n\ndef g():\n    pass\n";
        const string Stale = "def f():\n    ...\n\ndef g():";
        const string Replacement = "def f():\n    return 2\n\ndef g():";
        await server.CallAsync("write_text", new() { ["path"] = probe, ["content"] = Content });
        try
        {
            var text = batched
                ? await server.CallAsync("edit_text", new() { ["path"] = probe, ["edits"] = new object[] { Entry(Stale, Replacement) } })
                : await server.CallAsync("edit_text", new() { ["path"] = probe, ["oldText"] = Stale, ["newText"] = Replacement });

            Assert.Contains("a line of only ... is content", text, StringComparison.Ordinal);
            Assert.Equal(Content, await OnDiskAsync(probe));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = probe, ["delete"] = true });
        }
    }

    [Fact]
    public async Task EditText_RetryWithBesidePathOrIfUnchangedSince_IsRefusedNamingThemAndWritesNothing()
    {
        const string Probe = "terse-retry-arguments-probe.md";
        const string Stamp = "2000-01-01T00:00:00.0000000Z";
        await server.CallAsync("write_text", new() { ["path"] = Probe, ["content"] = "alpha\n" });
        try
        {
            var preview = await server.CallAsync("edit_text", new() { ["path"] = Probe, ["oldText"] = "alpha", ["newText"] = "beta", ["dryRun"] = true });
            var token = preview[(preview.LastIndexOf("retryWith=", StringComparison.Ordinal) + "retryWith=".Length)..].Split(' ', '\n')[0].Trim();

            var pathed = await server.CallAsync("edit_text", new() { ["retryWith"] = token, ["path"] = "other.md" });
            var stamped = await server.CallAsync("edit_text", new() { ["retryWith"] = token, ["ifUnchangedSince"] = Stamp });
            var both = await server.CallAsync("edit_text", new() { ["retryWith"] = token, ["path"] = "other.md", ["ifUnchangedSince"] = Stamp });

            Assert.Contains("ERROR InvalidArgument: path cannot ride beside retryWith=", pathed, StringComparison.Ordinal);
            Assert.Contains("ERROR InvalidArgument: ifUnchangedSince cannot ride beside retryWith=", stamped, StringComparison.Ordinal);
            Assert.Contains("path and ifUnchangedSince cannot ride beside retryWith=", both, StringComparison.Ordinal);
            Assert.Equal("alpha\n", await OnDiskAsync(Probe));
            Assert.DoesNotContain("ERROR", await server.CallAsync("edit_text", new() { ["retryWith"] = token }), StringComparison.Ordinal);
            Assert.Equal("beta\n", await OnDiskAsync(Probe));
        }
        finally
        {
            await server.CallAsync("write_text", new() { ["path"] = Probe, ["delete"] = true });
        }
    }
}
