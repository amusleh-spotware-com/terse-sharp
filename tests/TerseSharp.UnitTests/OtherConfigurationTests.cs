using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class OtherConfigurationTests
{
    [Fact]
    public void Merged_TakesTheConstantsTheOtherConfigurationEvaluatesAndKeepsWhatTheBuildAddsItself()
    {
        Assert.Equal(
            ["TRACE", "NET11_0", "RELEASE", "LIVE"],
            OtherConfiguration.Merged(["TRACE", "LOCAL", "NET11_0", "RELEASE"], ["TRACE", "DEBUG", "LOCAL"], ["TRACE", "LIVE", "RELEASE"]));
        Assert.Equal(["RELEASE", "DEBUG"], OtherConfiguration.Merged(["RELEASE"], ["DEBUG"], ["DEBUG", "RELEASE"]));
    }

    [Theory]
    [InlineData("Core(net11.0)", "net11.0")]
    [InlineData("Core", null)]
    [InlineData("Other(net11.0)", null)]
    public void Framework_IsReadOnlyFromTheSuffixAMultiTargetedProjectCarries(string name, string? expected) =>
        Assert.Equal(expected, OtherConfiguration.Framework(name, Path.Combine("src", "Core.csproj")));
}
