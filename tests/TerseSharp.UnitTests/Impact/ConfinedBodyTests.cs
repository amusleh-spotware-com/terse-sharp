namespace TerseSharp.UnitTests.Impact;

public sealed class ConfinedBodyTests
{
    private const string Reader = "public class T { private int held; public void Set(int x) { held = x; } public int Get() { return held; } public int Other() { return 0; } }";

    private const string Constant = "public class T { private int held; public void Set() { held = 1; } public int Get() { return held; } }";

    [Theory]
    [InlineData(Reader, "public class T { private int held; public void Set(int x) { held = x + 1; } public int Get() { return held; } public int Other() { return 0; } }")]
    [InlineData(Reader, "public class T { private int held; public void Set(int x) { held = x; } public int Get() { return held + missing; } public int Other() { return 0; } }")]
    [InlineData(Reader, "public class T { private int held; public void Set(int x) { held = x; } public int Get() { return held; } public int Other() { return held; } }")]
    [InlineData(Reader, "public class T { private int held; public void Set(int x) { held = x; } public int Get() { return held; } public int Other() { int unused; return 0; } }")]
    [InlineData("public class T { private int held = 1; public int Get() { return held; } public int Two() { return held; } }", "public class T { private int held = 1; public int Get() { return 0; } public int Two() { return held; } }")]
    public async Task ABodyEdit_CompilesItsOwnDocumentAlone(string before, string after)
    {
        using var probe = new ImpactProbe().Core("T.cs", before).Core("Far.cs", "public class Far { private int unread; }").Caller("C.cs", "public class C { }");

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.Equal(["T.cs"], Trees(verdict));
        Assert.True(verdict.Plan.Narrowed);
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }

    [Theory]
    [InlineData("the last read is gone", Constant, "public class T { private int held; public void Set() { held = 1; } public int Get() { return 0; } }")]
    [InlineData("the value written became a constant and nothing reads it", "public class T { private int held; public void Set(int x) { held = x; } }", "public class T { private int held; public void Set(int x) { held = 1; } }")]
    [InlineData("the last write is gone", Reader, "public class T { private int held; public void Set(int x) { } public int Get() { return held; } public int Other() { return 0; } }")]
    [InlineData("a local hides the field", Constant, "public class T { private int held; public void Set() { held = 1; } public int Get() { var held = 1; return held; } }")]
    [InlineData("another receiver", "public class T { private int held; public int A(T t, U u) { var from = t; return from.held; } public void B() { held = 1; } } public class U { public int held; }", "public class T { private int held; public int A(T t, U u) { var from = u; return from.held; } public void B() { held = 1; } } public class U { public int held; }")]
    [InlineData("the event is no longer raised", "public class T { private event System.Action Went; public void Go() { Went?.Invoke(); } }", "public class T { private event System.Action Went; public void Go() { } }")]
    [InlineData("a field gets an initial value", "public class T { private int held; public int Get() { return held; } }", "public class T { private int held = 1; public int Get() { return held; } }")]
    [InlineData("a pragma hides one of the two warnings", "#pragma warning disable CS0169\npublic class T { private int held; public int Get() { return 0; } }", "#pragma warning disable CS0169\npublic class T { private int held; public int Get() { return held; } }")]
    public async Task ABodyEditThatChangesWhichFieldsAreUsed_CompilesTheProject(string reason, string before, string after)
    {
        using var probe = new ImpactProbe().Core("T.cs", before).Core("Far.cs", "public class Far { }");

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.True(Assert.Single(verdict.Plan.Own).Whole, reason);
        Assert.True(verdict.Expected.Length > 0, reason);
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }

    [Fact]
    public async Task ABodyOfAPartialType_IsJudgedWithTheOtherParts()
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public partial class T { public string Name { get => field; set; } }")
            .Core("T.Make.cs", "public partial class T { public T() { } }")
            .Core("Far.cs", "public class Far { }");

        var verdict = await probe.EditedAsync("T.cs", "public partial class T { public string Name { get => field ?? string.Empty; set; } }");

        Assert.Equal(["T.Make.cs", "T.cs"], Trees(verdict));
        Assert.StartsWith("-1 CS", Assert.Single(verdict.Introduced), StringComparison.Ordinal);
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }

    [Theory]
    [InlineData("public class T { public int Go() { return 11; } }", false, "T.cs")]
    [InlineData("public class T { public int Go() { return 1111; } }", true, "")]
    public async Task ABodyAGeneratorReads_IsJudgedAgainWhenTheGeneratedCodeChanges(string after, bool replanned, string trees)
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public class T { public int Go() { return 22; } }")
            .Core("Far.cs", "public class Far { }")
            .Generated(new LengthGenerator());

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.Equal(replanned, verdict.Replanned);
        Assert.Equal(trees, string.Join(' ', verdict.Trees));
        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.Equal(replanned ? 1 : 0, verdict.Introduced.Length);
    }

    [Theory]
    [InlineData("public class T { public int Go() { return 1; } public int Second() { return 2; } }", false)]
    [InlineData("public class T { public int Go() { return 1; } public int Second() { return 2; } public int Third() { return 3; } }", true)]
    public async Task AGeneratorOfADependentThatReadsTheEditedType_IsRunAgain(string after, bool replanned)
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public class T { public int Go() { return 1; } }")
            .Caller("C.cs", "public class C { }")
            .Padded()
            .Generated(new MemberGenerator(), dependent: true);

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.Equal(replanned, verdict.Replanned);
        Assert.Equal(verdict.Expected, verdict.Introduced);
        Assert.Equal(replanned ? 1 : 0, verdict.Introduced.Length);
    }

    [Theory]
    [InlineData("public class T { private int held; public void Set(int x) { held = x; } public int Get() { return held; } public int Other() { return 0; } private int Added() => held; }", "T.cs")]
    [InlineData("public class T { private int held; public void Set(int x) { held = x; } public int Get() { return held; } }", "T.cs User.cs")]
    [InlineData("public class T { private int held; public void Set(int x) { held = x; } public int Get() { return held; } public int Other() { return 0; } public class Added { } }", "T.cs")]
    [InlineData("public class T { private int held; public void Set(int x) { held = x; } public int Get() { return held; } public int Other() { return 0; } private int added; }", "")]
    [InlineData("public class T { private int held; public void Set(int x) { held = x; } public int Other() { return 0; } }", "")]
    public async Task AMemberEdit_CompilesTheDocumentsOfItsProjectThatNameIt(string after, string trees)
    {
        using var probe = new ImpactProbe().Core("T.cs", Reader).Core("User.cs", "public class User { public int M(T t) => t.Other(); }").Core("Far.cs", "public class Far { }")
            .Core("A.cs", "public class A { }").Core("B.cs", "public class B { }").Core("D.cs", "public class D { }");

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.Equal(trees, string.Join(' ', verdict.Trees));
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }

    [Theory]
    [InlineData("a body", "public partial class T { public string Name { get; } = null; public int Get() { return 1; } }", "Made.cs T.cs")]
    [InlineData("an initializer", "public partial class T { public string Name { get; } = string.Empty; public int Get() { return 0; } }", "")]
    [InlineData("a member", "public partial class T { public string Name { get; } = null; public int Get() { return 0; } private int Added() => 1; }", "")]
    public async Task AnEditInAPartThatAnotherFileConstructs_CompilesTheProjectOnlyWhereItMayMoveWhatThatPartCannotTell(string reason, string after, string trees)
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public partial class T { public string Name { get; } = null; public int Get() { return 0; } }")
            .Core("Made.cs", "[assembly: System.CLSCompliant(true)] public partial class T { public T() { } }")
            .Core("Far.cs", "public class Far { }").Core("A.cs", "public class A { }").Core("B.cs", "public class B { }").Core("D.cs", "public class D { }");

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.Equal((reason, trees), (reason, string.Join(' ', verdict.Trees)));
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }

    [Theory]
    [InlineData("class", "=> field ?? string.Empty;", "=> field;")]
    [InlineData("class", "=> field;", "=> field ?? string.Empty;")]
    [InlineData("class", "{ return field ?? string.Empty; }", "{ return field; }")]
    [InlineData("record", "=> field ?? string.Empty;", "=> field;")]
    [InlineData("record", "=> field;", "=> field ?? string.Empty;")]
    public async Task AGetterThatReadsItsField_InATypeAnotherFileConstructs_CompilesTheProject(string kind, string before, string after)
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", Getter(kind, before))
            .Core("Made.cs", $"#nullable enable\npublic partial {kind} T(int Count) {{ public int Twice => Count * 2; }}")
            .Core("Far.cs", "public class Far { }").Core("A.cs", "public class A { }").Core("B.cs", "public class B { }").Core("D.cs", "public class D { }");

        var verdict = await probe.EditedAsync("T.cs", Getter(kind, after));

        Assert.Equal([], Trees(verdict));
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }

    private static string Getter(string kind, string body) =>
        $"#nullable enable\npublic partial {kind} T {{ public string Name {{ get {body} set; }} }}";

    [Theory]
    [InlineData("public class T { public int Get() { return 1; } }")]
    [InlineData("public class T { public int Get() { return 0; } private int Added() => 1; }")]
    public async Task AnEditInACompliantAssembly_CompilesItsOwnDocumentAlone(string after)
    {
        using var probe = new ImpactProbe()
            .Core("T.cs", "public class T { public int Get() { return 0; } }")
            .Core("Marks.cs", "[assembly: System.CLSCompliant(true)]")
            .Core("Far.cs", "public class Far { }").Core("A.cs", "public class A { }").Core("B.cs", "public class B { }").Core("D.cs", "public class D { }");

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.Equal(["T.cs"], Trees(verdict));
        Assert.Equal(verdict.Expected, verdict.Introduced);
    }

    private static string[] Trees(ImpactVerdict verdict) => verdict.Trees;

    [Theory]
    [InlineData("public partial class T { public T() { } }", "public partial class T { public string Name = null; public int Get() { return 0; } }", "public partial class T { public string Name = null; public int Get() { return 1; } }")]
    [InlineData("public partial class T { public T() { } }", "public partial class T { public System.Func<int> Name = () => 1; public int Get() { return 0; } }", "public partial class T { public System.Func<int> Name = () => { int at; return at; }; public int Get() { return 0; } }")]
    [InlineData("public class Other { static void Main() { } }", "public class T { static void Main(int count) { } public int Get() { return 0; } }", "public class T { static void Main(int count) { } public int Get() { return 1; } }")]
    [InlineData("[assembly: System.CLSCompliant(true)] public class Order { }", "public class order { public int Get() { return 0; } }", "public class order { public int Get() { return 1; } }")]
    public async Task ABodyEditInAFileThatIsJudgedWithOthers_AnswersWhatAFullCompileAnswers(string beside, string before, string after)
    {
        using var probe = new ImpactProbe().Runnable().Core("T.cs", before).Core("Beside.cs", beside).Core("Far.cs", "public class Far { }");

        var verdict = await probe.EditedAsync("T.cs", after);

        Assert.Equal(verdict.Expected, verdict.Introduced);
    }
}
