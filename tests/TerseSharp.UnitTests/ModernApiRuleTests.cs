using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ModernApiRuleTests
{
    private const string Usings = "using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Text; using System.Text.RegularExpressions; using System.Threading.Tasks;\n";

    private const string Rows = "record Order(int Id); record Line(int OrderId, string Text); ";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.ModernApi);

    [Theory]
    [InlineData("IEnumerable<string> Run(List<Order> orders, List<Line> lines) => orders.GroupJoin(lines, order => order.Id, line => line.OrderId, (order, found) => new { order, found }).SelectMany(row => row.found.DefaultIfEmpty(), (row, line) => row.order.Id + line?.Text);", "orders.LeftJoin(lines, order => order.Id, line => line.OrderId, (left, right) => ...)")]
    [InlineData("IEnumerable<int> Run(List<Order> orders, List<Line> lines) => orders.GroupJoin(lines, order => order.Id, line => line.OrderId, (order, found) => (order, found), EqualityComparer<int>.Default).SelectMany(row => row.found.DefaultIfEmpty(), (row, line) => row.order.Id);", "orders.LeftJoin(lines, order => order.Id, line => line.OrderId, (left, right) => ..., EqualityComparer<int>.Default)")]
    [InlineData("IEnumerable<int> Run(List<Order> orders, List<Line> lines) => orders.GroupJoin(lines, order => order.Id, line => line.OrderId, (order, found) => new { order, found }).SelectMany(row => row.found.DefaultIfEmpty(), (row, line) => row.order.Id).Concat(lines.Select(line => line.OrderId));", "orders.LeftJoin(lines, order => order.Id, line => line.OrderId, (left, right) => ...); use FullJoin if the Concat adds the rows only lines has")]
    public void Findings_ForAnOuterJoinByHand_NameTheJoin(string member, string fix) =>
        AssertFinding(Rows + member, "GroupJoin, SelectMany and DefaultIfEmpty write a left join by hand", fix);

    [Theory]
    [InlineData("IEnumerable<int> Run(List<Order> orders, List<Line> lines) => orders.GroupJoin(lines, order => order.Id, line => line.OrderId, (order, found) => new { order, found }).SelectMany(row => row.found.DefaultIfEmpty(new Line(0, \"\")), (row, line) => line.OrderId);")]
    [InlineData("IEnumerable<int> Run(List<Order> orders, List<Line> lines) => orders.GroupJoin(lines, order => order.Id, line => line.OrderId, (order, found) => new { order, found }).SelectMany(row => row.found.DefaultIfEmpty(), (row, line) => row.found.Count());")]
    [InlineData("IEnumerable<int> Run(List<Order> orders, List<Line> lines) => orders.GroupJoin(lines, order => order.Id, line => line.OrderId, (order, found) => new { order, found }).SelectMany(row => row.found, (row, line) => row.order.Id);")]
    [InlineData("IQueryable<int> Run(IQueryable<Order> orders, IQueryable<Line> lines) => orders.GroupJoin(lines, order => order.Id, line => line.OrderId, (order, found) => new { order, found }).SelectMany(row => row.found.DefaultIfEmpty(), (row, line) => row.order.Id);")]
    public void Findings_ForAGroupJoinThatNeedsItsGroup_AreNone(string member) => AssertSilent(Rows + member);

    [Theory]
    [InlineData("IEnumerable<string> Run(List<string> names) => names.OrderBy(_ => Guid.NewGuid());", "sorts by Guid.NewGuid() to shuffle", "names.Shuffle()")]
    [InlineData("IEnumerable<(string, int)> Run(List<string> names) => names.Select((name, at) => (name, at));", "numbers the items by hand", "names.Index(), which yields (Index, Item)")]
    [InlineData("IEnumerable<(int, string)> Run(List<string> names) => names.Select((name, at) => (at, name));", "numbers the items by hand", "names.Index(), which yields (Index, Item)")]
    [InlineData("int Run() => new Random().Next();", "creates a Random of its own", "Random.Shared")]
    [InlineData("readonly Random _random = new(); int Run() => _random.Next();", "creates a Random of its own", "Random.Shared")]
    [InlineData("long Run(long start) => Environment.TickCount - start;", "Environment.TickCount turns negative after 24.9 days", "Environment.TickCount64, kept in a long")]
    [InlineData("bool Run(int id) { try { Process.GetProcessById(id); return true; } catch (ArgumentException) { return false; } }", "Process.GetProcessById(id) throws for a process that is gone, and this try expects that", "Process.TryGetProcessById(id, out var process)")]
    [InlineData("bool Run(int id) { try { Process.GetProcessById(id); return true; } catch { return false; } }", "Process.GetProcessById(id) throws for a process that is gone, and this try expects that", "Process.TryGetProcessById(id, out var process)")]
    public void Findings_ForAMemberTheFrameworkReplaced_NameTheNewOne(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("IEnumerable<string> Run(List<string> names) => names.OrderBy(name => name.Length);")]
    [InlineData("IQueryable<string> Run(IQueryable<string> names) => names.OrderBy(_ => Guid.NewGuid());")]
    [InlineData("IEnumerable<(string, int)> Run(List<string> names) => names.Select((name, at) => (name, at + 1));")]
    [InlineData("IEnumerable<string> Run(List<string> names) => names.Select((name, at) => name + at);")]
    [InlineData("int Run() => new Random(42).Next();")]
    [InlineData("sealed class Random { public int Next() => 4; } int Run() => new Random().Next();")]
    [InlineData("int Run() => new Random(Environment.TickCount).Next();")]
    [InlineData("int Run(int start) => unchecked(Environment.TickCount - start);")]
    [InlineData("uint Run(uint start) => (uint)Environment.TickCount - start;")]
    [InlineData("int Run() => Environment.TickCount & int.MaxValue;")]
    [InlineData("long Run() => Environment.TickCount64;")]
    [InlineData("static class Clock { public static int TickCount => 4; } int Run() => Clock.TickCount;")]
    [InlineData("Process Run(int id) => Process.GetProcessById(id);")]
    [InlineData("bool Run(int id) { try { Process.GetProcessById(id); return true; } catch (InvalidOperationException) { return false; } }")]
    [InlineData("bool Run(int id) { try { Process.GetProcessById(id); return true; } catch (ArgumentException) { throw; } }")]
    [InlineData("bool Run(int id) { try { Process.GetProcessById(id).Kill(); return true; } catch { return false; } }")]
    public void Findings_ForAMemberThatStillFits_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("int Run(Regex regex, string text) { var sum = 0; foreach (Match match in regex.Matches(text)) sum += match.Index; return sum; }", "regex.Matches(text) allocates a Match per hit", "foreach (var match in regex.EnumerateMatches(text))")]
    [InlineData("int Run(Regex regex, string text) { var sum = 0; foreach (Match match in regex.Matches(text)) sum += int.Parse(match.Value); return sum; }", "regex.Matches(text) allocates a Match per hit", "foreach (var match in regex.EnumerateMatches(text)), with text.AsSpan(match.Index, match.Length) for match.Value")]
    [InlineData("int Run(string text) { var sum = 0; foreach (var part in Regex.Split(text, \"[,;]\")) sum += int.Parse(part); return sum; }", "Regex.Split(text, \"[,;]\") allocates a string per part", "foreach (var range in Regex.EnumerateSplits(text, \"[,;]\")), with text.AsSpan()[range] for part")]
    public void Findings_ForARegexLoopThatOnlyLooks_NameTheStreamingForm(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("void Run(Regex regex, string text, List<string> found) { foreach (Match match in regex.Matches(text)) found.Add(match.Groups[1].Value); }")]
    [InlineData("void Run(Regex regex, string text, List<int> found) { foreach (Match match in regex.Matches(text)) found.Add(match.Captures.Count); }")]
    [InlineData("void Run(Regex regex, string text, List<int> found) { foreach (Match match in regex.Matches(text)) found.Add(match.NextMatch().Index); }")]
    [InlineData("void Run(Regex regex, string text, List<string> found) { foreach (Match match in regex.Matches(text)) found.Add(match.Value); }")]
    [InlineData("void Run(Regex regex, string text, List<Match> found) { foreach (Match match in regex.Matches(text)) found.Add(match); }")]
    [InlineData("void Run(Regex regex, string text, List<Func<int>> found) { foreach (Match match in regex.Matches(text)) found.Add(() => match.Index); }")]
    [InlineData("async Task Run(Regex regex, string text) { foreach (Match match in regex.Matches(text)) await Task.Delay(match.Index); }")]
    [InlineData("IEnumerable<int> Run(Regex regex, string text) { foreach (Match match in regex.Matches(text)) yield return match.Index; }")]
    [InlineData("int Run(string text) { var sum = 0; foreach (var part in Regex.Split(text, \"([,;])\")) sum += part.Length; return sum; }")]
    [InlineData("int Run(Regex regex, string text) { var sum = 0; foreach (var part in regex.Split(text, 4)) sum += part.Length; return sum; }")]
    [InlineData("void Run(string text, List<string> found) { foreach (var part in Regex.Split(text, \",\")) found.Add(part); }")]
    [InlineData("int Run(string text) { var sum = 0; foreach (var part in text.Split(',', 4)) sum += part.Length; return sum; }")]
    public void Findings_ForARegexLoopThatKeepsItsObjects_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("void Run(string text) { if (text is null) throw new ArgumentNullException(nameof(text)); }", "guards text by hand", "ArgumentNullException.ThrowIfNull(text)")]
    [InlineData("void Run(string text) { if (text == null) { throw new ArgumentNullException(\"text\"); } }", "guards text by hand", "ArgumentNullException.ThrowIfNull(text)")]
    [InlineData("void Run(int count) { if (count < 0) throw new ArgumentOutOfRangeException(nameof(count)); }", "guards count by hand", "ArgumentOutOfRangeException.ThrowIfNegative(count)")]
    [InlineData("void Run(long count) { if (count <= 0) throw new ArgumentOutOfRangeException(nameof(count)); }", "guards count by hand", "ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count)")]
    [InlineData("void Run(int count, int most) { if (count >= most) throw new ArgumentOutOfRangeException(nameof(count)); }", "guards count by hand", "ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(count, most)")]
    [InlineData("void Run(int count) { if (count < 1 || count > 10) throw new ArgumentOutOfRangeException(nameof(count)); }", "guards count by hand", "ArgumentOutOfRangeException.ThrowIfLessThan(count, 1); ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 10)")]
    [InlineData("void Run(int count) { if (count is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(count)); }", "guards count by hand", "ArgumentOutOfRangeException.ThrowIfLessThan(count, 1); ArgumentOutOfRangeException.ThrowIfGreaterThan(count, 10)")]
    public void Findings_ForAGuardWrittenByHand_NameTheThrowHelper(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("void Run(string text) { if (text is null) throw new ArgumentNullException(nameof(text), \"Name the file\"); }")]
    [InlineData("void Run(string text) { if (text is not null) throw new ArgumentNullException(nameof(text)); }")]
    [InlineData("void Run(string text, string other) { if (text is null) throw new ArgumentNullException(nameof(other)); }")]
    [InlineData("void Run(int? count) { if (count is null) throw new ArgumentNullException(nameof(count)); }")]
    [InlineData("void Run(string text) { if (text is null) throw new ArgumentNullException(nameof(text)); else Console.WriteLine(text); }")]
    [InlineData("string Run(string? text) => text ?? throw new ArgumentNullException(nameof(text));")]
    [InlineData("void Run(int count) { if (count < 0) throw new ArgumentOutOfRangeException(nameof(count), \"Pass a size\"); }")]
    [InlineData("void Run(double ratio) { if (ratio < 0) throw new ArgumentOutOfRangeException(nameof(ratio)); }")]
    [InlineData("void Run(uint count) { if (count > 5) throw new ArgumentOutOfRangeException(nameof(count)); }")]
    [InlineData("void Run(int count, bool strict) { if (strict && count < 0) throw new ArgumentOutOfRangeException(nameof(count)); }")]
    [InlineData("void Run(string text) { if (text.Length > 5) throw new ArgumentOutOfRangeException(nameof(text)); }")]
    public void Findings_ForAGuardNoHelperMatches_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("int Run(params int[] values) { var sum = 0; foreach (var value in values) sum += value; return sum; }", "params int[] values allocates an array per call", "params ReadOnlySpan<int> values")]
    [InlineData("string Run(string name, params string[] values) => values.Length > 0 ? values[0] : name;", "params string[] values allocates an array per call", "params ReadOnlySpan<string> values")]
    [InlineData("int _size; public int Size { get => _size; set { if (value > 0) _size = value; } }", "_size is used by Size alone", "write field instead of _size and delete its declaration")]
    [InlineData("private string? _name; public string Name => _name ??= Guid.NewGuid().ToString();", "_name is used by Name alone", "write field instead of _name and delete its declaration")]
    [InlineData("int _size = 4; public int Size { get => _size; set => _size = Math.Max(0, value); }", "_size is used by Size alone", "write field instead of _size and delete its declaration, and move = 4 to the property")]
    [InlineData("string? _name = null; public string Name => _name ??= Guid.NewGuid().ToString();", "_name is used by Name alone", "write field instead of _name and delete its declaration")]
    [InlineData("int _size = 0; public int Size { get => _size; set => _size = Math.Max(0, value); }", "_size is used by Size alone", "write field instead of _size and delete its declaration")]
    [InlineData("static void Set(ref int target, int value) => target = value; int _size; public int Size { get => _size; set => Set(ref _size, value); }", "_size is used by Size alone", "write field instead of _size and delete its declaration")]
    public void Findings_ForAnOlderDeclaration_NameTheNewSyntax(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("int[] Run(params int[] values) => values;")]
    [InlineData("int Run(params int[] values) => values.Sum();")]
    [InlineData("void Run(params int[] values) => values[0] = 4;")]
    [InlineData("Func<int> Run(params int[] values) => () => values.Length;")]
    [InlineData("IEnumerable<int> Run(params int[] values) { foreach (var value in values) yield return value; }")]
    [InlineData("async Task<int> Run(params int[] values) { await Task.Yield(); return values.Length; }")]
    [InlineData("public virtual int Run(params int[] values) => values.Length;")]
    [InlineData("[Obsolete] int Run(params int[] values) => values.Length;")]
    [InlineData("int Run(params int[] values) => values.Length; int Run(params ReadOnlySpan<int> values) => values.Length;")]
    [InlineData("interface ISum { int Run(params int[] values); } sealed class Sum : ISum { public int Run(params int[] values) => values.Length; }")]
    [InlineData("int Run(int[] values) => values.Length;")]
    [InlineData("int _size; public int Size { get => _size; set => _size = value; }")]
    [InlineData("int _size; public int Size { get { return _size; } set { _size = value; } }")]
    [InlineData("int _size; public int Size { get => _size; set => _size = Math.Max(0, value); } int Twice() => _size * 2;")]
    [InlineData("int? _size; public int Size => _size ??= 4;")]
    [InlineData("[ThreadStatic] static string? _name; public static string Name => _name ??= \"a\";")]
    [InlineData("int _size; public int Size { get => _size; set { _size = Math.Max(0, value); Console.WriteLine(nameof(_size)); } }")]
    [InlineData("[Serializable] sealed class Box { int _size; public int Size { get => _size; set => _size = Math.Max(0, value); } }")]
    public void Findings_ForADeclarationThatNeedsItsForm_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("static class Texts { public static bool IsBlank(this string? text) => text is null; }", "IsBlank", "extension(string? text) { public bool IsBlank() => ...; }")]
    [InlineData("static class Texts { public static T Or<T>(this T? value, T other) where T : class => value ?? other; }", "Or", "extension<T>(T? value) where T : class { public T Or(T other) => ...; }")]
    public void Findings_ForAThisMethod_ShowTheExtensionBlock(string source, string name, string fix)
    {
        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal((name + " is an extension method in the older this form", fix, PolicyAction.Warn), (finding.Measured, finding.Fix, finding.Action));
    }

    [Theory]
    [InlineData("static partial class Texts { public static partial void Write(this string text); public static partial void Write(this string text) { } }")]
    [InlineData("static class Texts { public static TOut To<TIn, TOut>(this TIn value, System.Func<TIn, TOut> map) => map(value); }")]
    [InlineData("static class Texts { public static T Read<T>(this string text, T other) => other; }")]
    [InlineData("static class Texts { extension(string? text) { public bool IsBlank() => text is null; } }")]
    [InlineData("static class Texts { public static bool IsBlank(string? text) => text is null; }")]
    public void Findings_ForAThisMethodThatCannotMove_AreNone(string source)
    {
        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    [Theory]
    [InlineData("int _size; public int Size { get => _size; set => _size = Math.Max(0, value); }", LanguageVersion.CSharp13)]
    [InlineData("int Run(params int[] values) => values.Length;", LanguageVersion.CSharp12)]
    [InlineData("async Task<int> Run(Regex regex, string text) { await Task.Yield(); var sum = 0; foreach (Match match in regex.Matches(text)) sum += match.Index; return sum; }", LanguageVersion.CSharp12)]
    public void Findings_ForSyntaxTheLanguageDoesNotHave_AreNone(string member, LanguageVersion language)
    {
        var older = Probe with { Language = language };
        var source = Sample(member);

        Assert.Empty(older.Errors(source));
        Assert.Empty(older.Measured(source));
        Assert.Single(Probe.Measured(source));
    }

    [Fact]
    public void Findings_ForAThisMethodBeforeExtensionBlocks_AreNone()
    {
        var older = Probe with { Language = LanguageVersion.CSharp13 };

        Assert.Empty(older.Measured("static class Texts { public static bool IsBlank(this string? text) => text is null; }"));
    }

    [Fact]
    public void Findings_ForAFrameworkWithoutTheMember_AreNone()
    {
        var older = Probe with
        {
            References = [.. Probe.References.Where(static reference => reference.Display?.EndsWith("System.Diagnostics.Process.dll", StringComparison.Ordinal) is not true)],
            Others = ["namespace System.Diagnostics; public sealed class Process { public static Process GetProcessById(int id) => new(); }"],
        };
        var source = Sample("bool Run(int id) { try { Process.GetProcessById(id); return true; } catch (ArgumentException) { return false; } }");

        Assert.Empty(older.Errors(source));
        Assert.Empty(older.Measured(source));
    }

    [Fact]
    public void Findings_ForAFieldAnotherPartReads_AreNone()
    {
        var split = Probe with { Others = ["public partial class Sample { int Twice() => _size * 2; }"] };
        var source = Sample("int _size; public int Size { get => _size; set => _size = Math.Max(0, value); }");

        Assert.Empty(split.Errors(source));
        Assert.Empty(split.Measured(source));
    }

    private static void AssertFinding(string member, string measured, string fix)
    {
        var source = Sample(member);

        Assert.Empty(Probe.Errors(source));

        var finding = Assert.Single(Probe.Findings(source));

        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    private static void AssertSilent(string member)
    {
        var source = Sample(member);

        Assert.Empty(Probe.Errors(source));
        Assert.Empty(Probe.Measured(source));
    }

    private static string Sample(string member) => Usings + "public partial class Sample { " + member + " }\n";
}
