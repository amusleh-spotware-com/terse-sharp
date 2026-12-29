using System.Reflection;
using ModelContextProtocol.Server;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class ReplayEscapeTests
{
    [Theory]
    [InlineData("load_workspace", "reload", "reload=true re-runs it")]
    [InlineData("analyze", "maxResults", "a changed argument such as maxResults= re-runs it")]
    [InlineData("get_diagnostics", "maxResults", "a changed argument such as maxResults= re-runs it")]
    [InlineData("gate", "verbose", "a changed argument such as verbose= re-runs it")]
    public void Verbatim_NamesAnArgumentTheReplayedToolDeclares(string tool, string argument, string expected)
    {
        var runs = new UnchangedRun();

        runs.Remember("key", "stamp", "0 diagnostics", 0);

        var replay = runs.Verbatim(tool, "key", "stamp", 1);

        Assert.NotNull(replay);
        Assert.EndsWith(expected, replay, StringComparison.Ordinal);
        Assert.Contains(Parameters(tool), parameter => string.Equals(parameter.Name, argument, StringComparison.Ordinal));
    }

    private static ParameterInfo[] Parameters(string tool) => typeof(UnchangedRun).Assembly.GetTypes()
        .SelectMany(static type => type.GetMethods())
        .Single(method => string.Equals(method.GetCustomAttribute<McpServerToolAttribute>()?.Name, tool, StringComparison.Ordinal))
        .GetParameters();
}
