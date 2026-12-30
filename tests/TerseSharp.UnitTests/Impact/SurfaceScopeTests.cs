namespace TerseSharp.UnitTests.Impact;

public sealed class SurfaceScopeTests
{
    private const string Held = "public class T { public T() { } public void Go() { } private int Kept() => 1; }";

    [Theory]
    [InlineData(Held, "public class T { public T() { } public void Go() { } private int Kept() => 1; private int Added() => 2; }")]
    [InlineData(Held, "public class T { public T() { } public void Go() { } }")]
    [InlineData(Held, "public class T { public T() { } public void Go() { } private long Kept(int x) => x; }")]
    [InlineData(Held, "public class T { public T() { } private T(int x) { } public void Go() { } private int Kept() => 1; }")]
    [InlineData(Held, "public class T { public T() { } static T() { } public void Go() { } private int Kept() => 1; }")]
    [InlineData(Held, "public class T { public T() { } public void Go() { } private int Kept() => held; private int held = 3; }")]
    [InlineData(Held, "public class T { public T() { } public void Go() { } private int Kept() => Seed; private const int Seed = 3; }")]
    [InlineData(Held, "public class T { public T() { } public void Go() { } private int Kept() => new Inner().X; private class Inner { public int X => 1; } }")]
    [InlineData(Held, "public class T { public T() { } public void Go() { } private int Kept() => 1; internal void Near() { } }")]
    [InlineData(Held, "public class T { public T() { } public void Go() { } private int Kept() => 1; private protected void Near() { } }")]
    [InlineData(Held, Held + " internal class Helper { public int X => 1; }")]
    [InlineData(Held, "using System; " + Held)]
    [InlineData("public struct S { public int X; private int Kept() => 1; }", "public struct S { public int X; private int Kept() => 1; private int Added() => X; }")]
    [InlineData("public interface I { private void Kept() { } }", "public interface I { private void Kept() { } private void Added() { } }")]
    public async Task AnEditNoOtherProjectCanSee_CompilesItsOwnProjectAlone(string before, string after)
    {
        using var probe = new ImpactProbe().Core("T.cs", before).Caller("C.cs", "public class C { }").Padded();

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.True(verdict.Plan.Narrowed);
        Assert.Empty(verdict.Compiled);
        Assert.Single(verdict.Plan.Projects);
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }

    [Theory]
    [InlineData("public class T { public void Go() { } public void Added() { } }", "")]
    [InlineData("public class T { public void Go(int x) { } }", "Caller:C.cs")]
    [InlineData("public class T { public void Go() { } public event System.Action Raised = null!; }", "")]
    [InlineData("public class T { public void Go() { } } public enum Kind { A }", "")]
    [InlineData("public class T { public void Go() { } } namespace Other { public class New { } }", "")]
    public async Task AnEditOfTheSurface_CompilesOnlyTheDocumentsThatNameIt(string after, string compiled)
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public class T { public void Go() { } }")
            .Caller("C.cs", "public class C { public void M(T t) => t.Go(); }")
            .Padded();

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.False(verdict.Plan.Narrowed);
        Assert.Equal(compiled, string.Join(' ', verdict.Compiled));
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }

    [Theory]
    [InlineData("public class New { public void Go() { } }", "")]
    [InlineData("public static class New { public static string Go(this T t, int x = 0) => string.Empty; }", "Caller:C.cs")]
    [InlineData("namespace T1.T2 { public class New { } }", "")]
    public async Task ANewFile_CompilesOnlyTheDocumentsThatNameWhatItDeclares(string created, string compiled)
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public class T { public void Go() { } }")
            .Caller("C.cs", "public class C { public void M(T t) => t.Go(); }")
            .Padded();

        var verdict = await probe.CreatedAsync("New.cs", created);

        Assert.Equal(compiled, string.Join(' ', verdict.Compiled));
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }
}
