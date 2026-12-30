using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core.Impact;

namespace TerseSharp.UnitTests.Impact;

public sealed class InterceptionsTests
{
    private const string Intercepting = "static class I { [System.Runtime.CompilerServices.InterceptsLocation(1, \"\")] static void Go() { } }";

    [Theory]
    [InlineData(true, Intercepting, true)]
    [InlineData(false, Intercepting, false)]
    [InlineData(true, "static class I { const string Name = \"InterceptsLocation\"; }", false)]
    public async Task AreHeldAsync_IsTrueOnlyWhereTheAttributeIsWrittenInAProjectThatTurnsInterceptorsOn(bool enabled, string source, bool expected)
    {
        using var workspace = new AdhocWorkspace();
        var options = CSharpParseOptions.Default.WithFeatures(enabled ? [new("InterceptorsNamespaces", "Any")] : []);
        var project = workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Default, "Any", "Any", LanguageNames.CSharp, parseOptions: options));
        var document = project.AddDocument("I.cs", source);

        Assert.Equal(expected, await Interceptions.AreHeldAsync(document.Project, TestContext.Current.CancellationToken));
    }
}
