using System.Text.Json;

namespace TerseSharp.E2ETests;

public sealed class RuntimeSettingsE2ETests
{
    [Fact]
    public async Task TheServer_OptimizesHotCodeAtOnce_AndNeverRunsItInstrumented()
    {
        await using var file = File.OpenRead(Path.ChangeExtension(TerseServerFixture.ServerAssemblyPath(), "runtimeconfig.json"));
        using var settings = await JsonDocument.ParseAsync(file, cancellationToken: TestContext.Current.CancellationToken);
        var properties = settings.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties");

        Assert.False(properties.GetProperty("System.Runtime.TieredPGO").GetBoolean());
        Assert.Equal(0, properties.GetProperty("System.Runtime.TieredCompilation.CallCountingDelayMs").GetInt32());
        Assert.True(properties.GetProperty("System.GC.Server").GetBoolean());
    }
}
