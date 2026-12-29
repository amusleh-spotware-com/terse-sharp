using Microsoft.CodeAnalysis;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class PackedApiTests
{
    private const string Packed = "<PackageId>Shop</PackageId>";

    private const string Usings = "using System.Collections.Generic; using System.Threading.Tasks; ";

    [Theory]
    [InlineData("public class Shop { public int Sum(params int[] values) => values.Length; }", Packed, false)]
    [InlineData("public class Shop { public int Sum(params int[] values) => values.Length; }", "", true)]
    [InlineData("public class Shop { internal int Sum(params int[] values) => values.Length; }", Packed, true)]
    [InlineData("class Shop { public int Sum(params int[] values) => values.Length; }", Packed, true)]
    public async Task Findings_ForAParamsArray_LeaveThePublicOneOfAPackage(string source, string properties, bool found) =>
        Assert.Equal(found, await FixesAsync(new(PolicyRule.ModernApi), source, properties) is ["params ReadOnlySpan<int> values"]);

    [Theory]
    [InlineData(Packed, 0)]
    [InlineData("", 1)]
    public async Task Findings_ForAListHandedOut_LeaveThePublicOneOfAPackage(string properties, int count) =>
        Assert.Equal(count, (await FixesAsync(new(PolicyRule.ImmutableData), Usings + "public sealed class Shop { public List<int> Find() => []; }", properties)).Length);

    [Theory]
    [InlineData(Packed, "await work in an async caller, Run cannot become async")]
    [InlineData("", "make Run async and await work")]
    public async Task Findings_ForABlockedTask_KeepTheReturnTypeOfAPackage(string properties, string fix) =>
        Assert.Equal([fix], await FixesAsync(new(PolicyRule.BlockingWait), Usings + "public class Shop { public int Run(Task<int> work) => work.Result; }", properties));

    [Theory]
    [InlineData(Packed, "add an overload of Run that takes a CancellationToken cancellationToken")]
    [InlineData("", "add CancellationToken cancellationToken = default as the last parameter of Run")]
    public async Task Findings_ForAMethodWithoutAToken_KeepTheParametersOfAPackage(string properties, string fix) =>
        Assert.Equal([fix], await FixesAsync(new(PolicyRule.AcceptToken), Usings + "public class Shop { public async Task Run() { await Task.Delay(10); } }", properties));

    private static async Task<string[]> FixesAsync(CodeRuleProbe probe, string source, string properties)
    {
        MsBuildBootstrap.Ensure();
        var folder = Directory.CreateTempSubdirectory("terse-api-");

        try
        {
            var path = Path.Combine(folder.FullName, "Shop.csproj");
            await File.WriteAllTextAsync(path, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework>" + properties + "</PropertyGroup></Project>", TestContext.Current.CancellationToken);
            using var workspace = new AdhocWorkspace();
            var project = workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Create(), "Shop", "Shop", LanguageNames.CSharp, path));

            return [.. (probe with { Project = project }).Findings(source).Select(static finding => finding.Fix ?? "")];
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
