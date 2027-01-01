using TerseSharp.Core;

namespace TerseSharp.UnitTests.Git;

public sealed class GitConfigInputsTests
{
    private static readonly string Drive = Path.GetPathRoot(Path.GetTempPath()) ?? "/";
    private static readonly string Home = Path.Join(Drive, "home");
    private static readonly GitPlace Place = new(Path.Join(Drive, "repo", ".git"), Path.Join(Drive, "repo", ".git"), Path.Join(Drive, "repo"));
    private static readonly string Variables = $"user.name=x\nGIT_ATTR_GLOBAL={Home}/.config/git/attributes\nGIT_CONFIG_SYSTEM={Drive}etc/gitconfig\nGIT_CONFIG_GLOBAL={Home}/.config/git/config\nGIT_CONFIG_GLOBAL={Home}/.gitconfig\n";

    [Fact]
    public void Of_ForIncludesAndAttributes_NamesEveryFileThatDecides()
    {
        var inputs = GitConfigInputs.Of(Place, $"file:{Home}/.gitconfig\0include.path\nwork.cfg\0file:.git/config\0includeif.gitdir:x.path\n~/mine.cfg\0file:.git/config\0core.attributesfile\n~/attributes\0file:.git/config\0core.excludesfile\n~/ignored\0", Variables);

        Assert.NotNull(inputs);
        Assert.All(
            [Path.Join(Home, ".gitconfig"), Path.Join(Home, "work.cfg"), Path.Join(Home, "mine.cfg"), Path.Join(Home, "attributes"), Path.Join(Home, "ignored"), Path.Join(Home, ".config", "git", "ignore"), Path.Join(Place.Common, "info", "exclude"), Path.Join(Drive, "etc", "gitconfig"), Path.Join(Place.Common, "config"), Path.Join(Place.Common, "info", "attributes")],
            file => Assert.Contains(Path.GetFullPath(file), inputs));
    }

    [Theory]
    [InlineData("attr.tree\nHEAD")]
    [InlineData("log.showSignature\ntrue")]
    [InlineData("include.path\n%(prefix)/x")]
    [InlineData("core.attributesfile\nrelative")]
    public void Of_ForASettingThatCannotBeProven_ProvesNothing(string setting) =>
        Assert.Null(GitConfigInputs.Of(Place, $"file:.git/config\0{setting}\0", Variables));

    [Fact]
    public void Of_ForAGitThatDoesNotSayWhereItsConfigIs_ProvesNothing() => Assert.Null(GitConfigInputs.Of(Place, string.Empty, "GIT_EDITOR=vi\n"));
}
