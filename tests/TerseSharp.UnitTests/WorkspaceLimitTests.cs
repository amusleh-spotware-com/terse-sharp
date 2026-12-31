using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class WorkspaceLimitTests
{
    [Fact]
    public void Resolve_WithNeitherSource_KeepsTheDefault() =>
        Assert.Equal(WorkspaceLimit.Default, WorkspaceLimit.Resolve(null, null));

    [Theory]
    [InlineData(7, 0)]
    [InlineData(16, 0)]
    [InlineData(31, 3)]
    [InlineData(64, 12)]
    [InlineData(512, 12)]
    public void Allowed_WithNeitherSource_KeepsFourAndOneMoreForEachFourGigabytesUpToSixteen(int gigabytes, int spare) =>
        Assert.Equal(new WorkspaceAllowance(4, spare), WorkspaceLimit.Allowed(null, null, gigabytes * 1024L * 1024 * 1024));

    [Theory]
    [InlineData(2, null, 2)]
    [InlineData(null, "3", 3)]
    [InlineData(4, "9", 4)]
    public void Allowed_WithAChosenNumber_KeepsExactlyThatManyOnAnyMachine(int? option, string? environment, int kept) =>
        Assert.Equal(new WorkspaceAllowance(kept, 0), WorkspaceLimit.Allowed(option, environment, 512L * 1024 * 1024 * 1024));

    [Fact]
    public void Resolve_WithTheOption_TakesIt() =>
        Assert.Equal(1, WorkspaceLimit.Resolve(1, null));

    [Fact]
    public void Resolve_WithOnlyTheEnvironmentVariable_TakesIt() =>
        Assert.Equal(2, WorkspaceLimit.Resolve(null, "2"));

    [Fact]
    public void Resolve_WithBoth_PrefersTheOption() =>
        Assert.Equal(3, WorkspaceLimit.Resolve(3, "7"));

    [Theory]
    [InlineData("many")]
    [InlineData("")]
    public void Resolve_WithAnUnparsableEnvironmentVariable_KeepsTheDefault(string environment) =>
        Assert.Equal(WorkspaceLimit.Default, WorkspaceLimit.Resolve(null, environment));

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    public void Resolve_WithAParsableButOutOfRangeEnvironmentVariable_KeepsTheDefault(string environment) =>
        Assert.Equal(WorkspaceLimit.Default, WorkspaceLimit.Resolve(null, environment));

    [Fact]
    public void Resolve_WithASpacePaddedEnvironmentVariable_StillTakesIt() =>
        Assert.Equal(2, WorkspaceLimit.Resolve(null, " 2 "));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Resolve_WithAnUnusableOption_KeepsTheDefaultRatherThanTheEnvironmentVariable(int option) =>
        Assert.Equal(WorkspaceLimit.Default, WorkspaceLimit.Resolve(option, "5"));
}
