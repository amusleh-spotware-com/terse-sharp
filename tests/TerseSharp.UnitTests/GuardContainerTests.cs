using System.Text.Json.Nodes;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class GuardContainerTests : IDisposable
{
    private const string Stored = "cat > PLAIN/run.sh <<'EOF'\n#!/bin/bash\ncd /src\ndotnet test\nEOF\n";

    private readonly DirectoryInfo plain = Directory.CreateTempSubdirectory("terse-container-");

    public void Dispose() => plain.Delete(recursive: true);

    [Theory]
    [InlineData("docker run --rm -v \"$PWD:/src\" img bash -c 'cd /src && dotnet test'")]
    [InlineData("docker exec web dotnet test")]
    [InlineData("docker compose run --rm sdk dotnet test")]
    [InlineData("podman run --rm img bash -c 'dotnet build && dotnet test'")]
    [InlineData("wsl -d Ubuntu -- bash -c 'dotnet test'")]
    [InlineData("docker run --rm \\\n  -v \"$PWD:/src\" \\\n  img \\\n  dotnet test")]
    [InlineData("docker run --rm img:1 \\\n  bash -c 'dotnet test' # note")]
    [InlineData("docker run --rm img:1 \\\n  dotnet test # it's a note")]
    [InlineData("# note\ndocker run --rm img:1 \\\n  dotnet test")]
    [InlineData("docker run --rm -i img bash <<'EOF'\ncd /src && dotnet test\nEOF")]
    [InlineData("docker run --rm -i \\\n  img bash <<'EOF'\ndotnet test\nEOF")]
    [InlineData("wsl -d Ubuntu -- bash -s <<'EOF'\ndotnet test\nEOF")]
    [InlineData(Stored + "docker run --rm -v PLAIN:/t img bash /t/run.sh")]
    [InlineData(Stored + "docker run --rm \\\n  -v PLAIN:/t \\\n  img bash /t/run.sh")]
    public void Guard_ForACommandThatOnlyRunsInAContainer_AllowsIt(string template)
    {
        var verdict = Bash(template);

        Assert.False(verdict.Denied, verdict.Reason);
    }

    [Theory]
    [InlineData(Stored + "bash PLAIN/run.sh")]
    [InlineData(Stored + "docker run --rm -v PLAIN:/t img bash /t/run.sh | bash PLAIN/run.sh")]
    [InlineData(Stored + "docker run --rm img cat <(bash PLAIN/run.sh)")]
    [InlineData("docker run --rm -i img cat <<'EOF' | bash\ndotnet test\nEOF")]
    [InlineData("docker run --rm -i img bash <<'EOF'\nnpm test\nEOF\ndotnet build")]
    [InlineData("docker run --rm \\\n  img \\\n  dotnet test\ndotnet build")]
    [InlineData("docker run --rm img npm test && \\\n  dotnet build")]
    [InlineData("# docker run img \\\ndotnet test")]
    [InlineData("docker run --rm img # note \\\ndotnet build")]
    [InlineData("docker run --rm \\\n  img true # note\ndotnet build")]
    [InlineData("npm run \\\n  img \\\n  && dotnet test")]
    public void Guard_ForAReplacedCommandBesideAContainer_DeniesItAndRewritesNothing(string template)
    {
        var verdict = Bash(template);

        Assert.True(verdict.Denied, template);
        Assert.Null(verdict.Rewrite);
    }

    [Fact]
    public void Guard_ForAContainerRunInABatch_KeepsItAsWrittenAndStripsTheLocalBuild()
    {
        var verdict = Bash("docker run --rm img bash -c 'dotnet test'; dotnet build");

        Assert.True(verdict.Denied);
        Assert.Equal("docker run --rm img bash -c 'dotnet test'", verdict.Rewrite);
    }

    private GuardVerdict Bash(string template) =>
        ToolGuard.Inspect("Bash", new JsonObject { ["command"] = template.Replace("PLAIN", plain.FullName.Replace('\\', '/'), StringComparison.Ordinal) }, Fixtures.RepositoryRoot);
}
