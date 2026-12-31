using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class MarkedFoldersTests : IDisposable
{
    private static readonly string[] Patterns = ["*.sln", "*.slnx", "*.slnf", "*.csproj", "*.fsproj", "*.vbproj"];

    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("terse-marked-");

    [Theory]
    [InlineData()]
    [InlineData("notes.md", "A.csproj.user", "B.slnx.bak")]
    [InlineData("B.csproj", "A.csproj", "Z.slnf", "C.slnx")]
    [InlineData("A.vbproj", ".sln")]
    public void Find_ForAnyFolder_AnswersWhatOnePatternAfterAnotherFinds(params string[] files)
    {
        foreach (var file in files)
            Write(file);

        Directory.CreateDirectory(Path.Combine(folder.FullName, "Folder.sln"));

        Assert.Equal(Patterns.SelectMany(folder.EnumerateFiles).FirstOrDefault()?.FullName, MarkedFolders.Find(folder));
    }

    [Fact]
    public void Find_AfterAMarkerAppearsOrGoes_SeesItAtOnce()
    {
        Directory.SetLastWriteTimeUtc(folder.FullName, DateTime.UnixEpoch);
        Assert.Null(MarkedFolders.Find(folder));

        Write("App.slnx");
        Assert.Equal(Path.Combine(folder.FullName, "App.slnx"), MarkedFolders.Find(folder));

        File.Delete(Path.Combine(folder.FullName, "App.slnx"));
        Assert.Null(MarkedFolders.Find(folder));
    }

    [Fact]
    public void Find_ForAFolderThatDoesNotExist_IsNull() => Assert.Null(MarkedFolders.Find(new(Path.Combine(folder.FullName, "absent"))));

    public void Dispose() => folder.Delete(recursive: true);

    private void Write(string name) => File.WriteAllText(Path.Combine(folder.FullName, name), string.Empty);
}
