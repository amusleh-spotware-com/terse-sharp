namespace TerseSharp.UnitTests.Impact;

public sealed class SurfaceLeakTests
{
    private const string Constant = "public class T { private const int Seed = 1; public const int Shown = Seed; }";
    private const string Doubled = "public class C { public int M(int x) { switch (x) { case T.Shown: return 1; case 2: return 2; default: return 0; } } }";

    [Theory]
    [InlineData("a private constructor takes the default one away", "public class T { }", "public class T { private T() { } }", "public class C { public object M() => new T(); }", "CS0122")]
    [InlineData("a private field makes a struct managed", "public struct T { public int X; }", "public struct T { public int X; private object o; }", "public class C { void N<TValue>() where TValue : unmanaged { } public void M() => N<T>(); }", "CS8377")]
    [InlineData("a private field of a struct has to be assigned", "public struct T { public int X; }", "public struct T { public int X; private int y; }", "public class C { public T M() { T t; t.X = 1; return t; } }", "CS0165")]
    [InlineData("a private auto property of a struct is a field", "public struct T { public int X; }", "public struct T { public int X; private int Y { get; set; } }", "public class C { public T M() { T t; t.X = 1; return t; } }", "CS0165")]
    [InlineData("a private constant feeds a public one", Constant, "public class T { private const int Seed = 2; public const int Shown = Seed; }", Doubled, "CS0152")]
    [InlineData("a constant after a changed field", "public class T { public int Free = 1; public const int Shown = 1; }", "public class T { public int Free = 2; public const int Shown = 2; }", Doubled, "CS0152")]
    [InlineData("a private nested type hides the one a public constant reads", "public static class N { public const int V = 1; } public class T { public const int Shown = N.V; }", "public static class N { public const int V = 1; } public class T { public const int Shown = N.V; private static class N { public const int V = 2; } }", Doubled, "CS0152")]
    [InlineData("a base of an internal interface", "public interface IShown { } internal interface IHeld { } public class T : IHeld { }", "public interface IShown { } internal interface IHeld : IShown { } public class T : IHeld { }", "public class C { void N(object o) { } int N(IShown s) => 1; public void M() { int x = 0; var r = N(new T()); } }", null)]
    [InlineData("an explicit implementation", "public interface I { void Go(); } public class B { } public abstract class T : I { void I.Go() { } }", "public interface I { void Go(); } public class B { } public abstract class T { }", "public class C { public I M(T t) => t; }", "CS0266")]
    [InlineData("an implicit conversion", "public class T { public static implicit operator int(T t) => 1; }", "public class T { }", "public class C { public int M(T t) => t; }", "CS0029")]
    [InlineData("an indexer", "public class T { public int this[int i] => i; }", "public class T { }", "public class C { public int M(T t) => t[0]; }", "CS0021")]
    [InlineData("a pattern method", "public class T { public System.Collections.Generic.List<int>.Enumerator GetEnumerator() => default; }", "public class T { }", "public class C { public void M(T t) { foreach (var x in t) { } } }", "CS1579")]
    [InlineData("a value moved by an inserted enum member", "public enum T { A, B } public class U { public const int Shown = (int)T.B; }", "public enum T { A, X, B } public class U { public const int Shown = (int)T.B; }", "public class C { public int M(int x) { switch (x) { case U.Shown: return 1; case 2: return 2; default: return 0; } } }", "CS0152")]
    [InlineData("a base type", "public class B { } public class T : B { }", "public class B { } public class T { }", "public class C { public B M(T t) => t; }", "CS0029")]
    [InlineData("a constructor named by nobody", "public class T { public T(int x) { } } public class U { public static void Take(T t) { } }", "public class T { public T(string x) { } } public class U { public static void Take(T t) { } }", "public class C { public void M() => U.Take(new(1)); }", "CS1503")]
    [InlineData("an implicit base constructor call", "public class T { public T() { } }", "public class T { public T(int x) { } }", "public class C : T { }", "CS7036")]
    [InlineData("a required member", "public class T { }", "public class T { public required int X { get; set; } }", "public class C { public object M() => new T(); }", "CS9035")]
    [InlineData("an instance method that hides an extension", "public class T { }", "public class T { public string Go() => \"\"; }", "public static class E { public static int Go(this T t) => 1; public static int M(T t) => t.Go(); }", "CS0029")]
    [InlineData("a second extension method", "public class T { } public static class A { public static int Go(this T t) => 1; }", "public class T { } public static class A { public static int Go(this T t) => 1; } public static class B { public static int Go(this T t) => 1; }", "public class C { public int M(T t) => t.Go(); }", "CS0121")]
    [InlineData("an interface member", "public interface T { }", "public interface T { void Go(); }", "public class C : T { }", "CS0535")]
    [InlineData("an implementation taken from a base class", "public class T { public void Go(int x) { } }", "public class T { public void Go(string x) { } }", "public interface I { void Go(int x); } public class C : T, I { }", "CS0535")]
    [InlineData("an obsolete error", "public class T { public void Go() { } }", "public class T { [System.Obsolete(\"no\", true)] public void Go() { } }", "public class C { public void M(T t) => t.Go(); }", "CS0619")]
    [InlineData("a delegate signature", "public delegate void D(int x); public class T { public static void Take(D d) { } }", "public delegate void D(int x, int y); public class T { public static void Take(D d) { } }", "public class C { public void M() => T.Take(x => { }); }", "CS1593")]
    [InlineData("an attribute named without its suffix", "public class MarkAttribute : System.Attribute { }", "public class OtherAttribute : System.Attribute { }", "[Mark] public class C { }", "CS0246")]
    [InlineData("a collection built by an implicit constructor", "public class T : System.Collections.IEnumerable { public System.Collections.IEnumerator GetEnumerator() => null!; public void Add(int x) { } } public class U { public static void Take(T t) { } }", "public class T : System.Collections.IEnumerable { public T(int x) { } public System.Collections.IEnumerator GetEnumerator() => null!; public void Add(int x) { } } public class U { public static void Take(T t) { } }", "public class C { public void M() => U.Take([1]); }", "CS9214")]
    public async Task AnEditThatReachesTheCaller_ReportsWhatAFullCompileReports(string leak, string before, string after, string caller, string? id)
    {
        using var probe = new ImpactProbe().Core("T.cs", before).Caller("C.cs", caller).Padded();

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.True(id is null || verdict.Introduced.Any(found => found.StartsWith("+1 " + id + " C.cs", StringComparison.Ordinal)), leak + ": " + string.Join('\n', verdict.Introduced));
    }

    [Fact]
    public async Task APrivateConstantInOnePartOfAPartialType_FeedsThePublicOneInTheOther()
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public partial class T { private const int Seed = 1; }")
            .Core("T.Shown.cs", "public partial class T { public const int Shown = Seed; }")
            .Caller("C.cs", Doubled)
            .Padded();

        var verdict = await probe.EditedAsync("T.cs", "public partial class T { private const int Seed = 2; }");

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.Equal(["Caller"], verdict.Compiled);
        Assert.StartsWith("+1 CS0152 C.cs", Assert.Single(verdict.Introduced), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnInternalMember_ReachesTheProjectThatSeesTheInternals()
    {
        const string Friend = "[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"Caller\")]\n";

        using var probe = new ImpactProbe()
            .Core("T.cs", "public class T { internal static void Go() { } }")
            .Core("Friends.cs", Friend)
            .Caller("C.cs", "public class C { public void M() => T.Go(); }")
            .Padded();

        var verdict = await probe.EditedAsync("T.cs", "public class T { internal static void Went() { } }");

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.StartsWith("+1 CS0117 C.cs", Assert.Single(verdict.Introduced), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAbstractMember_ReachesATypeThatNamesNeitherTheMemberNorItsType()
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public abstract class T { }")
            .Caller("Alias.cs", "global using Root = T;")
            .Caller("Middle.cs", "public abstract class Middle : Root { }")
            .Caller("Leaf.cs", "public class Leaf : Middle { }")
            .Padded();

        var verdict = await probe.EditedAsync("T.cs", "public abstract class T { public abstract void Go(); }");

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.StartsWith("+1 CS0534 Leaf.cs", Assert.Single(verdict.Introduced), StringComparison.Ordinal);
        Assert.Equal(["Caller:Alias.cs+Leaf.cs+Middle.cs"], verdict.Compiled);
    }
}

public sealed class SurfaceRebindingTests
{
    private const string Held = "namespace N { public interface I { } public class T { } }";
    private const string Hiding = "namespace N.Sub { public class T : N.I { } }";
    private const string Bag = "[System.Runtime.CompilerServices.CollectionBuilder(typeof(Bags), \"Create\")] public readonly struct Bag<TItem> { public System.Collections.Generic.IEnumerator<TItem> GetEnumerator() => null!; } public static class Bags { public static Bag<TItem> Create<TItem>(System.ReadOnlySpan<TItem> items) => default; }";
    private const string Uses = "public class C { public N.I M() => N.Sub.U.Make(); }";

    [Theory]
    [InlineData("a type that leaves uncovers another of its name", Hiding, "", Uses, "+1 CS0266 C.cs")]
    [InlineData("a type that arrives covers another of its name", "", Hiding, "public class C { public object M() => N.Sub.U.Take(new N.I[0]); } public static class D { public static N.I M() => N.Sub.U.Make(); }", null)]
    [InlineData("a constant that arrives hides an inherited one", "namespace N.Sub { public class B { public const int V = 1; } public class K : B { public const int Shown = V; } }", "namespace N.Sub { public class B { public const int V = 1; } public class K : B { public new const int V = 2; public const int Shown = V; } }", "public class C { public int M(int x) { switch (x) { case N.Sub.K.Shown: return 1; case 2: return 2; default: return 0; } } }", "+1 CS0152 C.cs")]
    public async Task AnUnchangedDeclarationThatBindsAnew_ReachesTheCallerThatDoesNotNameTheChange(string leak, string before, string after, string caller, string? expected)
    {
        using var probe = new ImpactProbe()
            .Core("Held.cs", Held)
            .Core("U.cs", "namespace N.Sub { public static class U { public static T Make() => null!; public static object Take(object o) => o; } }")
            .Core("T.cs", before)
            .Caller("C.cs", caller)
            .Padded();

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.True(expected is null || verdict.Introduced.Any(found => found.StartsWith(expected, StringComparison.Ordinal)), leak + ": " + string.Join('\n', verdict.Introduced));
    }

    [Fact]
    public async Task ATypeThatLeavesASignatureUnresolved_CountsTheErrorsOfTheCallersToo()
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public readonly record struct T(int X); public readonly record struct R(int Total, Bag<T> Found);")
            .Core("Bag.cs", Bag)
            .Caller("C.cs", "public class C { public R M() => new R(1, []); }")
            .Padded();

        var verdict = await probe.EditedAsync("T.cs", "public readonly record struct R(int Total, Bag<T> Found);");

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.Contains(verdict.Introduced, static found => found.StartsWith("+1 CS0246 C.cs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AUsingThatLeavesASignatureUnresolved_CountsTheErrorsOfTheCallersToo()
    {
        const string Body = "public static class U { public static void Take(Bag<T> found) { } }";

        using var probe = new ImpactProbe()
            .Core("T.cs", "namespace Held { public class T { } }")
            .Core("U.cs", "using Held;\n" + Body)
            .Core("Bag.cs", Bag)
            .Caller("C.cs", "public class C { public void M() => U.Take([]); }")
            .Padded();

        var verdict = await probe.EditedAsync("U.cs", Body);

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.Contains(verdict.Introduced, static found => found.StartsWith("+1 CS0246 C.cs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ANewTypeNoDeclarationNames_CompilesNoDependent()
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public class T { }")
            .Caller("C.cs", "public class C { public T M(T t) => t; }")
            .Padded();

        var verdict = await probe.EditedAsync("T.cs", "public class T { } public class Fresh { public Fresh Next(Fresh other) => other; public bool Equals(Fresh other) => true; }");

        Assert.Empty(verdict.Introduced);
        Assert.DoesNotContain(verdict.Compiled, static project => project.StartsWith("Caller", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("a method", "public Order Take() => new();", "public Order Take() => new Order();", "new Desk().Take().Old", "CS1061")]
    [InlineData("a property", "public Order Take { get { return new(); } }", "public Order Take { get { return new Order(); } }", "new Desk().Take.Old", "CS1061")]
    [InlineData("a field", "public Order Take = new();", "public Order Take = new Order();", "new Desk().Take.Old", "CS1061")]
    [InlineData("a constructor", "public Desk() { } public Desk(Order order) { }", "public Desk() { } public Desk(Order order) { _ = order; }", "new Desk(new Held.V1.Order()).GetHashCode()", "CS1503")]
    public async Task AMemberWhoseBodyChangesWithTheUsing_ReachesItsCallers(string kind, string before, string after, string call, string error)
    {
        const string Orders = "namespace Held.V1 { public class Order { public int Old; } } namespace Held.V2 { public class Order { public int Fresh; } }";
        var caller = "public class C { public int M() => " + call + "; }";

        using var probe = new ImpactProbe()
            .Core("Orders.cs", Orders)
            .Core("Desk.cs", "using Held.V1;\npublic class Desk { " + before + " }")
            .Core("Own.cs", caller.Replace("class C", "class Own", StringComparison.Ordinal))
            .Caller("C.cs", caller)
            .Padded();

        var verdict = await probe.EditedAsync("Desk.cs", "using Held.V2;\npublic class Desk { " + after + " }");

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.True(verdict.Introduced.Count(found => found.StartsWith("+1 " + error, StringComparison.Ordinal)) is 2, kind + ": " + string.Join('\n', verdict.Introduced));
    }

    [Fact]
    public async Task AMemberWhoseBodyChangesWithANewHidingType_ReachesItsCallers()
    {
        const string Gears = "namespace Held.K1 { public class Gear { public int Old; } }";
        const string Hiding = " namespace Held { public class Gear { public int Fresh; } }";
        const string Box = "namespace Held { using K1; public class Box { public Gear Take() => new(); } }";

        using var probe = new ImpactProbe()
            .Core("Gears.cs", Gears + Box)
            .Caller("C.cs", "public class C { public int M() => new Held.Box().Take().Old; }")
            .Padded();

        var verdict = await probe.EditedAsync("Gears.cs", Gears + Box.Replace("new()", "new Gear()", StringComparison.Ordinal).Replace("using K1;", "", StringComparison.Ordinal) + Hiding);

        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.StartsWith("+1 CS1061 C.cs", Assert.Single(verdict.Introduced), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATypeInSystem_WhichTheCompilerMayUseUnnamed_CompilesEveryDependent()
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public class T { }")
            .Caller("C.cs", "public class C { }")
            .Padded();

        var verdict = await probe.CreatedAsync("Fresh.cs", "namespace System.Runtime.CompilerServices { public static class Fresh { } }");

        Assert.Equal(["Caller"], verdict.Compiled);
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }
}