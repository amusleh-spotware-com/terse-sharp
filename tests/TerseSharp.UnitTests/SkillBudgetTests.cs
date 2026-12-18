using System.Globalization;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SkillBudgetTests
{
    private const string Skill = "src/TerseSharp.Server/Assets/SKILL.md";

    [Theory]
    [InlineData(@"C:\repo\src\TerseSharp.Server\Assets\SKILL.md", true)]
    [InlineData("/repo/src/TerseSharp.Server/Assets/SKILL.md", true)]
    [InlineData("src/TerseSharp.Server/Assets/SKILL.md", true)]
    [InlineData("/repo/docs/Assets/SKILL.md", false)]
    [InlineData("/repo/src/TerseSharp.Server/Assets/skill.md", false)]
    [InlineData("/repo/src/NotTerseSharp.Server/Assets/SKILL.md", false)]
    [InlineData("SKILL.md", false)]
    public void IsShippedSkill_MatchesOnlyTheServersEmbeddedSkill(string path, bool expected) =>
        Assert.Equal(expected, SkillBudget.IsShippedSkill(path));

    [Fact]
    public void Stamp_CountsTheSkillAsCiChecksItOut_IgnoringCarriageReturns()
    {
        const string Path = "/repo/src/TerseSharp.Server/Assets/SKILL.md";

        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"\nbudget={SkillBudget.Tokens} used=2 left={SkillBudget.Tokens - 2}"),
            SkillBudget.Stamp(Path, requested: true, "ab\r\ncd\r\n"));
        Assert.Equal(string.Empty, SkillBudget.Stamp(Path, requested: false, "ab\ncd\n"));
        Assert.Equal(string.Empty, SkillBudget.Stamp("/repo/README.md", requested: true, "ab\ncd\n"));
    }

    [Fact]
    public void Stamp_OverTheBudget_SaysByHowMuch()
    {
        var text = new string('x', (SkillBudget.Tokens + 1) * 4);

        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"\nbudget={SkillBudget.Tokens} used={SkillBudget.Tokens + 1} over=1 cut=4 chars"),
            SkillBudget.Stamp("/r/src/TerseSharp.Server/Assets/SKILL.md", requested: true, text));
    }

    [Fact]
    public void Stamp_OverByAPartialToken_CutsTheExactCharactersAboveTheCeiling()
    {
        var text = new string('x', (SkillBudget.Tokens * 4) + 1);

        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"\nbudget={SkillBudget.Tokens} used={SkillBudget.Tokens + 1} over=1 cut=1 chars"),
            SkillBudget.Stamp("/r/src/TerseSharp.Server/Assets/SKILL.md", requested: true, text));
    }

    [Fact]
    public void Stamp_AtTheCeilingWithCarriageReturns_StaysOnTheLeftForm()
    {
        var text = new string('x', SkillBudget.Tokens * 4) + "\r\r";

        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"\nbudget={SkillBudget.Tokens} used={SkillBudget.Tokens} left=0"),
            SkillBudget.Stamp("/r/src/TerseSharp.Server/Assets/SKILL.md", requested: true, text));
    }

    [Fact]
    public void Trailer_OnTheShippedSkillOnly_RendersTheBudgetOnTheSameLine()
    {
        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"  budget={SkillBudget.Tokens} used=2 left={SkillBudget.Tokens - 2}"),
            SkillBudget.Trailer(Skill, string.Empty, "ab\r\ncd\r\n"));
        Assert.Equal(string.Empty, SkillBudget.Trailer("/repo/README.md", string.Empty, "ab\ncd\n"));
    }

    [Fact]
    public void Trailer_OverTheBudget_NamesTheTokensTheEditAdded()
    {
        var before = new string('x', (SkillBudget.Tokens - 10) * 4);
        var after = new string('x', (SkillBudget.Tokens + 2) * 4);

        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"  budget={SkillBudget.Tokens} used={SkillBudget.Tokens + 2} over=2 cut=8 chars added=12\ncut candidates: L1-1 ~{SkillBudget.Tokens + 2} tok"),
            SkillBudget.Trailer(Skill, before, after));
    }

    [Fact]
    public void Trailer_ForANetCutThatStaysOver_ReportsANegativeAddition()
    {
        var before = new string('x', (SkillBudget.Tokens + 5) * 4);
        var after = new string('x', (SkillBudget.Tokens + 1) * 4);

        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"  budget={SkillBudget.Tokens} used={SkillBudget.Tokens + 1} over=1 cut=4 chars added=-4\ncut candidates: L1-1 ~{SkillBudget.Tokens + 1} tok"),
            SkillBudget.Trailer(Skill, before, after));
    }

    [Fact]
    public void Trailer_OverTheBudget_NamesTheThreeLongestBlocksOfTheTouchedSectionAsCutCandidates()
    {
        var head = "# Skill\n\n" + new string('x', SkillBudget.Tokens * 4) + "\n\n## Rules\n\n";
        var tail = "\n\n" + new string('y', 400) + "\n\n- item " + new string('z', 200) + "\n\n| a | " + new string('w', 40) + " |\n";

        var trailer = SkillBudget.Trailer(Skill, head + "short" + tail, head + "shorter" + tail);

        Assert.EndsWith("\ncut candidates: L9-9 ~100 tok, L11-11 ~52 tok, L13-13 ~12 tok", trailer, StringComparison.Ordinal);
    }

    [Fact]
    public void Trailer_UnderTheBudget_NamesNoCutCandidates()
    {
        var trailer = SkillBudget.Trailer(Skill, "# Skill\n\nshort\n", "# Skill\n\nshorter\n");

        Assert.DoesNotContain("cut candidates", trailer, StringComparison.Ordinal);
    }
}
