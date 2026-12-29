using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class BranchShapeRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.BranchShape);

    [Theory]
    [InlineData("int Run(int x) { if (x == 1) return 5; if (x == 2) return 6; if (x == 3) return 7; return 8; }", "3 if arms in a row test x", "return x switch { 1 => 5, 2 => 6, 3 => 7, _ => 8 }")]
    [InlineData("void Run(int x) { int y; if (x < 0) y = 5; else if (0 == x) y = 6; else if (x <= 9) { y = 7; } else y = 8; Use(y); }", "3 if arms in a row test x", "y = x switch { < 0 => 5, 0 => 6, <= 9 => 7, _ => 8 }")]
    [InlineData("int Run(object x) { if (x is string text) return text.Length; if (x is int[] many) return many.Length; if (x is Node) return 1; return 0; }", "3 if arms in a row test x", "return x switch { string text => text.Length, int[] many => many.Length, Node => 1, _ => 0 }")]
    [InlineData("int Run(Kind x) { if (x == Kind.A) return 1; else if (Kind.B == x) return 2; else if (x == Kind.C) return 3; throw new ArgumentException(\"x\"); }", "3 if arms in a row test x", "return x switch { Kind.A => 1, Kind.B => 2, Kind.C => 3, _ => throw new ArgumentException(\"x\") }")]
    [InlineData("int Run(string x) { if (x == null) return 1; if (x == \"a\" || x == \"b\") return 2; if (x is \"c\") return 3; return 4; }", "3 if arms in a row test x", "return x switch { null => 1, \"a\" or \"b\" => 2, \"c\" => 3, _ => 4 }")]
    [InlineData("int Run(Node x) { if (x.Size == 1) return 5; if (x.Size == 2) return 6; if (x.Size == 3) return 7; if (x.Size == 4) return 8; if (x.Size == 5) return 9; return 0; }", "5 if arms in a row test x.Size", "return x.Size switch { 1 => 5, 2 => 6, 3 => 7, 4 => 8, ..., _ => 0 }")]
    [InlineData("int Run(int x, bool ready) { if (ready) return 4; if (x == 1) return 5; if (x == 2) return 6; if (x == 3) return 7; return 8; }", "3 if arms in a row test x", "return x switch { 1 => 5, 2 => 6, 3 => 7, _ => 8 }")]
    [InlineData("int Run(int? x) { switch (x) { default: if (x == null) return 5; if (x == 2) return 6; if (x > 3) return 7; return 8; } }", "3 if arms in a row test x", "return x switch { null => 5, 2 => 6, > 3 => 7, _ => 8 }")]
    public void Findings_ForALadderOnOneValue_WriteTheSwitch(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("int Run(int x) { if (x == 1) return 5; if (x == 2) return 6; return 8; }")]
    [InlineData("int Run(int x, int y) { if (x == 1) return 5; if (y == 2) return 6; if (x == 3) return 7; return 8; }")]
    [InlineData("int Run(int x) { if (x == 1) return 5; if (x == 2) { Use(x); return 6; } if (x == 3) return 7; return 8; }")]
    [InlineData("int Run(int x, int y) { if (x == 1) return 5; if (x == y) return 6; if (x == 3) return 7; return 8; }")]
    [InlineData("int Run() { if (Next() == 1) return 5; if (Next() == 2) return 6; if (Next() == 3) return 7; return 8; }")]
    [InlineData("void Run(int x) { var y = 0; if (x == 1) y = 5; else if (x == 2) y = 6; else if (x == 3) y = 7; Use(y); }")]
    [InlineData("void Run(int x) { var y = 0; if (x == 1) y = 5; if (x == 2) y = 6; if (x == 3) y = 7; y = 8; Use(y); }")]
    [InlineData("void Run(int x) { int y = 0, z = 0; if (x == 1) y = 5; else if (x == 2) z = 6; else if (x == 3) y = 7; else y = 8; Use(y + z); }")]
    [InlineData("int Run(int x) { if (x == 1) return 5; if (x == 2) return 6; if (x == 3) return 7; Use(x); return 8; }")]
    [InlineData("object Run(int x) { if (x == 1) return 5; if (x == 2) return 6.5; if (x == 3) return 7; return 8; }")]
    [InlineData("int Run(int x) { if (x == 1.5) return 5; if (x == 2.5) return 6; if (x == 3.5) return 7; return 8; }")]
    [InlineData("int Run(double x) { if (x == double.NaN) return 5; if (x == 2) return 6; if (x == 3) return 7; return 8; }")]
    [InlineData("int Run(int x) { if (x == default) return 5; if (x == 2) return 6; if (x == 3) return 7; return 8; }")]
    [InlineData("int Run(object x) { if (x is not string text) return 5; if (x is \"a\") return 6; if (x is \"b\") return 7; return text.Length; }")]
    [InlineData("int Run(int x) {\n#if !SLOW\nif (x == 1) return 5;\n#endif\nif (x == 2) return 6; if (x == 3) return 7; return 8; }")]
    public void Findings_ForALadderASwitchCannotSay_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("int Run(int x) => x == 1 ? 5 : x == 2 ? 6 : 7;", "nests x == 2 ? 6 : 7 in another conditional", "x switch { 1 => 5, 2 => 6, _ => 7 }")]
    [InlineData("int Run(int x) => x < 1 ? 5 : (x < 3 ? 6 : x < 5 ? 7 : throw new ArgumentException(\"x\"));", "nests x < 3 ? 6 : x < 5 ? 7 : throw new ArgumentException(\"x\") in another conditional", "x switch { < 1 => 5, < 3 => 6, < 5 => 7, _ => throw new ArgumentException(\"x\") }")]
    [InlineData("int Run(bool a, bool b) => a ? 5 : b ? 6 : 7;", "nests b ? 6 : 7 in another conditional", "move b ? 6 : 7 into a method with a name")]
    [InlineData("int Run(bool a, bool b) => a ? (b ? 5 : 6) : 7;", "nests b ? 5 : 6 in another conditional", "move b ? 5 : 6 into a method with a name")]
    [InlineData("int Run(bool a, bool b) => (a ? b : !b) ? 6 : 7;", "nests a ? b : !b in another conditional", "move a ? b : !b into a method with a name")]
    public void Findings_ForAConditionalInAConditional_NameTheInnerOne(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("int Run(bool a) => a ? 5 : 6;")]
    [InlineData("int Run(bool a, bool b) => a ? Math.Abs(b ? 5 : 6) : 7;")]
    [InlineData("const int Size = 1 > 2 ? 5 : 2 > 3 ? 6 : 7;")]
    [InlineData("Expression<Func<int, int>> Run() => x => x == 1 ? 5 : x == 2 ? 6 : 7;")]
    public void Findings_ForAConditionalOfItsOwn_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("bool Run(bool ready) { if (ready) return true; return false; }", "returns true and false instead of ready", "return ready")]
    [InlineData("bool Run(bool ready) { if (ready) { return false; } else { return true; } }", "returns true and false instead of !ready", "return !ready")]
    [InlineData("bool Run(int x) { if (x > 1) return false; return true; }", "returns true and false instead of !(x > 1)", "return !(x > 1)")]
    [InlineData("bool Run(bool a, bool b) { if (!(a && b)) return false; return true; }", "returns true and false instead of a && b", "return a && b")]
    [InlineData("bool Run(Node? x) { if (x is null) return false; if (x.Size > 1) return true; return false; }", "returns true and false instead of x.Size > 1", "return x.Size > 1")]
    public void Findings_ForATruthSpelledOut_ReturnTheCondition(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("bool Run(bool a, bool b) { if (a) return true; if (b) return true; return false; }")]
    [InlineData("bool Run(bool a, bool b) { if (a) return true; else if (b) return true; else return false; }")]
    [InlineData("bool Run(bool a, bool b) { if (a) return true; return b; }")]
    [InlineData("bool Run(bool a) { if (a) return true; return true; }")]
    [InlineData("bool Run(bool a) { if (a) { Use(1); return true; } return false; }")]
    [InlineData("bool Run(Flag a) { if (a) return true; return false; }")]
    [InlineData("bool Run(bool a) {\n#if !SLOW\nif (a) return true;\n#endif\nreturn false; }")]
    public void Findings_ForAGuardThatDecides_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("bool Run(Node? x) => x is not null && x.Size == 3;", "tests x for null and then x.Size", "x is { Size: 3 }")]
    [InlineData("bool Run(Node? x, bool ready) => ready && x != null && x.Name == \"a\";", "tests x for null and then x.Name", "x is { Name: \"a\" }")]
    [InlineData("bool Run(Node? x) => null != x && Kind.B == x.Kind;", "tests x for null and then x.Kind", "x is { Kind: Kind.B }")]
    [InlineData("bool Run(int x) => x >= 1 && x <= 9;", "tests x against its two bounds one at a time", "x is >= 1 and <= 9")]
    [InlineData("bool Run(int x, bool ready) => ready && 0 < x && x < 9;", "tests x against its two bounds one at a time", "x is > 0 and < 9")]
    [InlineData("bool Run(char x) => x <= 'z' && x >= 'a';", "tests x against its two bounds one at a time", "x is <= 'z' and >= 'a'")]
    public void Findings_ForTwoTestsOfOneValue_WriteThePattern(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("bool Run(int x, int low, int high) => x >= low && x <= high;")]
    [InlineData("bool Run(int x, int y) => x >= 1 && y <= 9;")]
    [InlineData("bool Run(int x) => x >= 1 && x >= 5;")]
    [InlineData("bool Run(int x) => x < 1 || x > 5;")]
    [InlineData("bool Run(int x) => x >= 0.5 && x <= 1.5;")]
    [InlineData("bool Run() => Next() >= 1 && Next() <= 9;")]
    [InlineData("bool Run(int? x) => x != null && x.Value == 3;")]
    [InlineData("bool Run(Node? x, Node? y) => x != null && y!.Size == 3;")]
    [InlineData("bool Run(Node? x) => x != null && x.Next!.Size == 3;")]
    [InlineData("bool Run(Node? x) => x != null && x.Size > 3;")]
    [InlineData("bool Run(Node? x, int size) => x != null && x.Size == size;")]
    [InlineData("bool Run(Own? x) => x != null && x.Size == 3;")]
    [InlineData("bool Run(Heir? x) => x != null && x.Size == 3;")]
    [InlineData("Expression<Func<int, bool>> Run() => x => x >= 1 && x <= 9;")]
    [InlineData("Expression<Func<Node, bool>> Run() => x => x != null && x.Size == 3;")]
    [InlineData("const int Size = 3; const bool Fits = Size >= 1 && Size <= 9;")]
    public void Findings_ForTestsAPatternCannotJoin_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("int Run(int n) { if (n % 4 == 0) return 10; if (n % 4 == 1) return 20; if (n % 4 == 2) return 30; return 40; }", "3 if arms in a row test n % 4", "return (n % 4) switch { 0 => 10, 1 => 20, 2 => 30, _ => 40 }")]
    [InlineData("int Run(int n) { if ((n & 3) == 0) return 10; if ((n & 3) == 1) return 20; if ((n & 3) == 2) return 30; return 40; }", "3 if arms in a row test (n & 3)", "return (n & 3) switch { 0 => 10, 1 => 20, 2 => 30, _ => 40 }")]
    [InlineData("int Run(int n) => n % 3 == 0 ? 1 : n % 3 == 1 ? 2 : 3;", "nests n % 3 == 1 ? 2 : 3 in another conditional", "(n % 3) switch { 0 => 1, 1 => 2, _ => 3 }")]
    public void Findings_ForAnOperandLooserThanTheSwitch_KeepItInParentheses(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("bool Run(char x) => x >= '0' && x <= '9';")]
    [InlineData("bool Run(char x, bool ready) => ready && x >= '0' && x <= '9';")]
    public void Findings_ForADigitTest_LeaveItToTheDigitRule(string member) => AssertSilent(member);

    [Theory]
    [InlineData(LanguageVersion.CSharp7_3, "int Run(int x) { if (x == 1) return 5; if (x == 2) return 6; if (x == 3) return 7; return 8; }")]
    [InlineData(LanguageVersion.CSharp8, "int Run(int x) { if (x < 1) return 5; if (x < 2) return 6; if (x < 3) return 7; return 8; }")]
    [InlineData(LanguageVersion.CSharp8, "bool Run(int x) { return x >= 1 && x <= 9; }")]
    [InlineData(LanguageVersion.CSharp7_3, "bool Run(string x) { return x != null && x.Length == 3; }")]
    public void Findings_ForAPatternTheLanguageLacks_StaysSilent(LanguageVersion language, string member) =>
        Assert.Empty((Probe with { Language = language }).Measured("class Sample { " + member + " }"));

    [Theory]
    [InlineData(LanguageVersion.CSharp8, "int Run(int x) { if (x == 1) return 5; if (x == 2) return 6; if (x == 3) return 7; return 8; }", "return x switch { 1 => 5, 2 => 6, 3 => 7, _ => 8 }")]
    [InlineData(LanguageVersion.CSharp8, "bool Run(string x) { return x != null && x.Length == 3; }", "x is { Length: 3 }")]
    [InlineData(LanguageVersion.CSharp7_3, "int Run(int x) { return x == 1 ? 5 : x == 2 ? 6 : 7; }", "move x == 2 ? 6 : 7 into a method with a name")]
    public void Findings_ForAnOlderLanguage_OfferTheFormItHas(LanguageVersion language, string member, string fix) =>
        Assert.Equal([fix], (Probe with { Language = language }).Findings("class Sample { " + member + " }").Select(static finding => finding.Fix));

    private static void AssertFound(string member, string measured, string fix)
    {
        var found = Probe.Findings(Class(member));

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal([(measured, fix)], found.Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    private static void AssertSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    private static string Class(string member) =>
        "using System; using System.Linq.Expressions; enum Kind { A, B, C } class Node { public Kind Kind; public int Size { get; set; } public string Name = \"\"; public Node? Next; } "
        + "class Own { public int Size; public static bool operator ==(Own? left, Own? right) => false; public static bool operator !=(Own? left, Own? right) => true; public override bool Equals(object? other) => false; public override int GetHashCode() => 0; } class Heir : Own { } "
        + "class Flag { public static implicit operator bool(Flag flag) => true; } class Sample { int Next() => 1; void Use(int value) { } " + member + " }";
}
