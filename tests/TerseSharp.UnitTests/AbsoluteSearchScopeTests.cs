using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class AbsoluteSearchScopeTests
{
    [Fact]
    public void Rerooted_AnAbsoluteFile_SearchesItsDirectoryForThatFileOnly()
    {
        var directory = Directory.CreateTempSubdirectory("terse-i944-").FullName;

        try
        {
            var file = Path.Combine(directory, "pass4.txt");
            File.WriteAllText(file, "alpha Total beta\n");

            var rerooted = AbsoluteSearchScope.Rerooted(new TextSearchRequest(["Total"], file, Regex: false, MaxResults: 100), file);

            Assert.True(rerooted.IsOk);
            Assert.Equal(directory, rerooted.Value!.Root);
            Assert.Equal("pass4.txt", rerooted.Value.Glob);
            Assert.True(rerooted.Value.Globs.IsDefaultOrEmpty);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Rerooted_AnAbsoluteDirectory_SearchesEveryFileUnderIt()
    {
        var directory = Directory.CreateTempSubdirectory("terse-i944-").FullName;

        try
        {
            var rerooted = AbsoluteSearchScope.Rerooted(new TextSearchRequest(["Total"], directory, Regex: false, MaxResults: 100), directory);

            Assert.Equal(directory, rerooted.Value!.Root);
            Assert.Equal("**", rerooted.Value.Glob);
        }
        finally
        {
            Directory.Delete(directory);
        }
    }

    [Fact]
    public void Rerooted_AnAbsoluteGlob_RootsAtTheDirectoryBeforeTheFirstWildcard()
    {
        var directory = Directory.CreateTempSubdirectory("terse-i944-").FullName;

        try
        {
            var glob = Path.Combine(directory, "*.txt");
            var rerooted = AbsoluteSearchScope.Rerooted(new TextSearchRequest(["Total"], glob, Regex: false, MaxResults: 100), glob);

            Assert.Equal(directory, rerooted.Value!.Root);
            Assert.Equal("*.txt", rerooted.Value.Glob);
        }
        finally
        {
            Directory.Delete(directory);
        }
    }

    [Fact]
    public void Rerooted_AnAbsolutePathThatIsNotOnDisk_IsRefusedByName()
    {
        var missing = Path.Combine(Path.GetTempPath(), "terse-i944-no-such-file-7c1e.txt");
        var rerooted = AbsoluteSearchScope.Rerooted(new TextSearchRequest(["Total"], missing, Regex: false, MaxResults: 100), missing);

        Assert.False(rerooted.IsOk);
        Assert.Equal(TerseErrorCode.DocumentNotFound, rerooted.Error!.Code);
        Assert.Equal("'" + missing + "' is not on disk, so there is no file to search", rerooted.Error.Message);
    }

    [Fact]
    public void Rerooted_AnOutsidePathAmongSeveralGlobs_IsRefusedByNameInsteadOfDropped()
    {
        var outside = Path.Combine(Path.GetTempPath(), "dump", "pass4.txt");
        var rerooted = AbsoluteSearchScope.Rerooted(new TextSearchRequest(["Total"], outside, Regex: false, MaxResults: 100, Globs: [outside, "*.md"]), outside);

        Assert.Equal(TerseErrorCode.InvalidArgument, rerooted.Error!.Code);
        Assert.Contains("'" + outside + "' lies outside every loaded workspace", rerooted.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Relative_AnAbsolutePathInsideTheRoot_BecomesTheRootRelativeGlob()
    {
        var root = Path.Combine(Path.GetTempPath(), "terse-i944-root");

        Assert.Equal("src/A.cs", AbsoluteSearchScope.Relative(Path.Combine(root, "src", "A.cs"), root));
        Assert.Equal("**", AbsoluteSearchScope.Relative(root, root));
        Assert.Equal("src/**/*.cs", AbsoluteSearchScope.Relative("src/**/*.cs", root));
        Assert.Equal(Path.Combine(root + "Evil", "A.cs"), AbsoluteSearchScope.Relative(Path.Combine(root + "Evil", "A.cs"), root));
    }

    [Fact]
    public void Named_AFileGlobThatNamesAnExistingFile_AnswersItWithoutAWalk()
    {
        var directory = Directory.CreateTempSubdirectory("terse-i944-").FullName;

        try
        {
            File.WriteAllText(Path.Combine(directory, "pass4.txt"), "x");

            Assert.Equal(new WorkspacePath(Path.Combine(directory, "pass4.txt"), "pass4.txt"), AbsoluteSearchScope.Named(directory, "pass4.txt"));
            Assert.Null(AbsoluteSearchScope.Named(directory, "*.txt"));
            Assert.Null(AbsoluteSearchScope.Named(directory, "missing.txt"));
            Assert.Null(AbsoluteSearchScope.Named(directory, "../pass4.txt"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
