using TerseSharp.Core;
using TerseSharp.Server;

namespace TerseSharp.UnitTests;

public sealed class RunGroundTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "terse-ground");
    private static readonly string Nested = Path.Combine(Root, "trees", "agent-x");
    private static readonly string Fixture = Path.Combine(Root, "fixtures", "Shop");
    private static readonly RunGround.Checkout Main = new(Root, Git(Root, Path.Combine(Root, ".git", "HEAD")));
    private static readonly RunGround.Checkout Worktree = new(Nested, Git(Nested, Path.Combine(Root, ".git", "worktrees", "agent-x", "HEAD")));

    [Fact]
    public void Covers_AFileOfAWorktreeLoadedInsideTheRunsRoot_IsFalse()
    {
        var ground = RunGround.Between(Main, [Main, Worktree]);

        Assert.Equal([Nested], ground.Nested);
        Assert.False(ground.Covers(Path.Combine(Nested, "src", "Order.cs")));
        Assert.True(ground.Covers(Path.Combine(Root, "src", "Order.cs")));
    }

    [Fact]
    public void Covers_AFileOfTheCheckoutAroundTheWorktreeThatRan_IsFalse()
    {
        var ground = RunGround.Between(Worktree, [Main, Worktree]);

        Assert.Empty(ground.Nested);
        Assert.False(ground.Covers(Path.Combine(Root, "src", "Order.cs")));
        Assert.True(ground.Covers(Path.Combine(Nested, "src", "Order.cs")));
    }

    [Fact]
    public void Covers_AFileOfASecondSolutionOfTheSameCheckout_StaysTrue()
    {
        var ground = RunGround.Between(Main, [Main, Main with { Root = Fixture }]);

        Assert.True(ground.Covers(Path.Combine(Fixture, "Order.cs")));
    }

    [Fact]
    public void Covers_AFileOfAProjectOutsideTheSolutionFolder_IsTrue()
    {
        var library = Path.Combine(Path.GetTempPath(), "terse-ground-libs", "Core");
        var ground = RunGround.Between(Main, [Main]) with { Outside = [library] };

        Assert.True(ground.Covers(Path.Combine(library, "Order.cs")));
        Assert.False(ground.Covers(Path.Combine(library, "obj", "Order.g.cs")));
        Assert.False(ground.Covers(Path.Combine(Path.GetTempPath(), "terse-ground-libs", "Other", "Order.cs")));
    }

    private static GitContext Git(string root, string head) => new("main", Path.GetFileName(root)) { Root = root, HeadPath = head };
}
