using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GuardTargetTests : IDisposable
{
    private const string CoreProject = "project=\"src/TerseSharp.Core/TerseSharp.Core.csproj\"";
    private const string OtherBuild = "load_workspace path=\"OTHER\"  then  build project=\"OTHER/Investments.csproj\"";

    private readonly DirectoryInfo plain = Directory.CreateTempSubdirectory("terse-target-front-");
    private readonly DirectoryInfo dotnet = Directory.CreateTempSubdirectory("terse-target-backend-");

    public void Dispose()
    {
        plain.Delete(recursive: true);
        dotnet.Delete(recursive: true);
    }

    [Theory]
    [InlineData("dotnet build PLAIN/X.csproj")]
    [InlineData("dotnet build -c Release \"PLAIN/X.csproj\"")]
    [InlineData("dotnet test PLAIN/X.csproj --filter Foo")]
    [InlineData("dotnet clean PLAIN/X.csproj")]
    [InlineData("dotnet format PLAIN/X.sln")]
    [InlineData("dotnet msbuild PLAIN/X.csproj -t:Restore")]
    [InlineData("msbuild PLAIN/X.sln /p:Configuration=Release")]
    [InlineData("dotnet build PLAIN")]
    [InlineData("dotnet build --no-restore PLAIN/X.csproj")]
    [InlineData("dotnet test --project PLAIN/X.csproj --filter Foo")]
    [InlineData("dotnet build PLAIN/X.csproj -c Release -o PLAIN/out -p:OutputPath=PLAIN/bin -p:Version=1.2.3")]
    [InlineData("dotnet build --project=\"PLAIN/X.csproj\" PLAIN/X.csproj -p:Title=\"a b\"")]
    [InlineData("cd PLAIN && dotnet test -p:Version=1 --logger trx --results-directory out/results")]
    [InlineData("cd PLAIN && dotnet build")]
    [InlineData("(cd PLAIN && dotnet build)")]
    [InlineData("(cd PLAIN && dotnet build 2>&1 | tail -5)")]
    [InlineData("(cd PLAIN; dotnet build) 2>&1 | tail -5")]
    [InlineData("(cd PLAIN && dotnet build) && (cd PLAIN && dotnet test)")]
    [InlineData("(cd PLAIN && git status)")]
    public void Guard_ForABuildOutsideEveryDotNetTree_AllowsIt(string template)
    {
        var verdict = Bash(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData("dotnet build", "build")]
    [InlineData("dotnet build TerseSharp.slnx", "build")]
    [InlineData("dotnet build src/TerseSharp.Core/TerseSharp.Core.csproj", "build " + CoreProject)]
    [InlineData("dotnet build -c Release src/TerseSharp.Core", "build " + CoreProject)]
    [InlineData("dotnet clean src/TerseSharp.Core/TerseSharp.Core.csproj", "clean " + CoreProject)]
    [InlineData("dotnet test tests/TerseSharp.UnitTests --filter Foo", "run_tests project=\"tests/TerseSharp.UnitTests/TerseSharp.UnitTests.csproj\"")]
    [InlineData("cd src/TerseSharp.Core && dotnet build", "build " + CoreProject)]
    [InlineData("(cd src/TerseSharp.Core && dotnet build)", "build " + CoreProject)]
    [InlineData("cd src/TerseSharp.Server && dotnet build ../TerseSharp.Core/TerseSharp.Core.csproj", "build " + CoreProject)]
    public void Routing_ForABuildInsideTheTree_CarriesTheProjectTheCommandNames(string command, string routing)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Equal(routing, verdict.Routing);
    }

    [Theory]
    [InlineData("dotnet build OTHER/Investments.csproj", OtherBuild)]
    [InlineData("dotnet build OTHER", OtherBuild)]
    [InlineData("(cd OTHER && dotnet build)", OtherBuild)]
    [InlineData("dotnet clean OTHER/Investments.csproj", "clean path=\"OTHER/Investments.csproj\"")]
    [InlineData("dotnet format OTHER/Investments.csproj", "load_workspace path=\"OTHER\"  then  format, then cleanup fix=all")]
    [InlineData("(cd OTHER && git status)", "changed_files root=\"OTHER\"")]
    public async Task Routing_ForABuildInAnotherDotNetTree_NamesThatTreeAndItsProject(string template, string routing)
    {
        await File.WriteAllTextAsync(Path.Combine(dotnet.FullName, "Investments.csproj"), "<Project />", TestContext.Current.CancellationToken);

        var verdict = Bash(template);

        Assert.True(verdict.Denied, template);
        Assert.Equal(Placed(routing), verdict.Routing);
    }

    [Theory]
    [InlineData("dotnet build $TERSE_GUARD_NO_SUCH_VARIABLE/X.csproj")]
    [InlineData("dotnet build $TERSE_GUARD_NO_SUCH_VARIABLE")]
    [InlineData("dotnet build $(pwd)/X.csproj")]
    [InlineData("cd $TERSE_GUARD_NO_SUCH_VARIABLE; dotnet build X.csproj")]
    public void Guard_ForABuildWhoseTargetCannotBeRead_StillDeniesItWithTheBareCall(string command)
    {
        var verdict = Bash(command);

        Assert.True(verdict.Denied, command);
        Assert.Equal("build", verdict.Routing);
    }

    [Theory]
    [InlineData("cd PLAIN && dotnet build $TERSE_GUARD_NO_SUCH_VARIABLE")]
    [InlineData("(cd PLAIN); dotnet build")]
    [InlineData("(cd PLAIN && npm test); cat README.md")]
    [InlineData("(npm test) || cd PLAIN; cat README.md")]
    [InlineData("(npm test) | cd PLAIN; cat README.md")]
    [InlineData("(npm test) && (npm test) && cd PLAIN; cat README.md")]
    [InlineData("(cd PLAIN && cat a.txt) > README.md; dotnet build")]
    [InlineData("cd PLAIN && dotnet test --project=SERVED/tests/TerseSharp.UnitTests/TerseSharp.UnitTests.csproj")]
    [InlineData("cd PLAIN && dotnet test --solution:SERVED/TerseSharp.slnx")]
    [InlineData("cd PLAIN && dotnet watch --project SERVED/src/TerseSharp.Core test")]
    [InlineData("cd PLAIN && dotnet vstest SERVED/tests/a.dll")]
    [InlineData("cd PLAIN && dotnet test SERVED/tests/a.dll")]
    [InlineData("cd PLAIN && dotnet build X.csproj SERVED")]
    [InlineData("cd PLAIN && dotnet build @args.rsp")]
    [InlineData("cd PLAIN && dotnet test --project=\"SERVED/tests/TerseSharp.UnitTests/TerseSharp.UnitTests.csproj\"")]
    [InlineData("cd PLAIN && dotnet test --solution='SERVED/TerseSharp.slnx' --no-build")]
    [InlineData("cd PLAIN && dotnet watch --project=\"SERVED/src/TerseSharp.Core\" test")]
    [InlineData("cd PLAIN && dotnet test --test-modules='SERVED/tests/a.dll'")]
    [InlineData("cd PLAIN && dotnet build \"SERVED\"/TerseSharp.slnx -c Release")]
    [InlineData("cd PLAIN && dotnet build SERVED/Terse\\Sharp.slnx")]
    [InlineData("cd PLAIN && dotnet build -p:SolutionDir=SERVED/")]
    [InlineData("cd PLAIN && dotnet build \"-p:A=B;C=SERVED/x\"")]
    [InlineData("cd PLAIN && msbuild /p:Configuration=Release SERVED/TerseSharp.slnx")]
    [InlineData("dotnet test --diagnostic-output-directory PLAIN")]
    public void Guard_ForACommandThatMayStillRunInTheTree_DeniesItAndRewritesNothing(string template)
    {
        var verdict = Bash(template);

        Assert.True(verdict.Denied, template);
        Assert.Null(verdict.Rewrite);
    }

    private GuardVerdict Bash(string template) =>
        ToolGuard.Inspect("Bash", new JsonObject { ["command"] = Placed(template) }, Fixtures.RepositoryRoot);

    private string Placed(string template) => template
        .Replace("SERVED", Fixtures.RepositoryRoot.Replace('\\', '/'), StringComparison.Ordinal)
        .Replace("PLAIN", plain.FullName.Replace('\\', '/'), StringComparison.Ordinal)
        .Replace("OTHER", dotnet.FullName.Replace('\\', '/'), StringComparison.Ordinal);
}
