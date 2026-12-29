using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SuspiciousCodeRuleTests
{
    private static readonly CodeRuleProbe Probe = new(PolicyRule.SuspiciousCode)
    {
        Others =
        [
            "namespace Microsoft.Extensions.Logging; public interface ILogger { } public static class LoggerExtensions { public static void LogInformation(this ILogger logger, string? message, params object?[] args) { } }",
            "public static class Texts { public static bool IsBlank(this string? text) => text is null; }",
        ],
    };

    [Theory]
    [InlineData("bool Run(List<string> names) => names.First() == null;", "names.First() throws when nothing matches, it never returns null", "call FirstOrDefault, or drop the null test")]
    [InlineData("""string Run(List<string> names) { var name = names.Single(item => item.Length > 1); if (name is null) return ""; return name; }""", "names.Single(item => item.Length > 1) throws when nothing matches, it never returns null", "call SingleOrDefault, or drop the null test")]
    [InlineData("""string Run(Dictionary<string, string> map) => map["a"] ?? "";""", """map["a"] throws for a missing key, it never returns null""", """map.TryGetValue("a", out var value)""")]
    [InlineData("int Run(string text) { var length = text.Length; if (text == null) return 0; return length; }", "text.Length is used before this null test", "test text before the line above, or drop the test")]
    public void Findings_ForANullTestThatCannotHelp_SayWhy(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("bool Run(List<string> names) => names.FirstOrDefault() == null;")]
    [InlineData("bool Run(List<string?> names) => names.First() == null;")]
    [InlineData("bool Run(Dictionary<string, string?> map) => map[\"a\"] is null;")]
    [InlineData("bool Run(string[] names) => names[0] is null;")]
    [InlineData("bool Run(List<string> names, string? other) { var name = names.First(); name = other; return name is null; }")]
    [InlineData("\n#nullable disable\nbool Run(List<string> names) => names.First() == null;\n")]
    [InlineData("IQueryable<List<string>> Run(IQueryable<List<string>> all) => all.Where(names => names.First() == null);")]
    [InlineData("void Run(Exception error) { error = error.InnerException!; if (error == null) return; }")]
    [InlineData("int? Run(string? text) { var length = text?.Length; if (text is null) return 0; return length; }")]
    [InlineData("bool Run(string? text) { var blank = text.IsBlank(); if (text is null) return true; return blank; }")]
    [InlineData("bool Run(int? count) { var known = count.HasValue; if (count is null) return true; return known; }")]
    [InlineData("bool Run(string text, bool deep) { var longer = deep && text.Length > 1; if (text is null) return true; return longer; }")]
    [InlineData("string Run(string? text) { var name = nameof(text.Length); if (text is null) return name; return text; }")]
    public void Findings_ForANullTestThatCanSucceed_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("static int? _size; static int Size() => _size ??= 4;", "_size is a two-part value that two threads can fill at once", "hold it in a Lazy<T>, or fill it under a lock")]
    [InlineData("static readonly Dictionary<string, int> Table = []; void Run(string key) { Table.Remove(key); Table.Add(key, 1); }", "readers of Table miss key between Remove and Add", "Table[key] = 1")]
    [InlineData("void Run(Process process) { var text = new StringBuilder(); process.OutputDataReceived += (_, line) => text.AppendLine(line.Data); process.ErrorDataReceived += (_, line) => text.AppendLine(line.Data); }", "text is filled by both output handlers, which run on different threads", "give each handler its own StringBuilder, or append under one lock")]
    [InlineData("int Run(int length) { var sum = 0; for (uint i = 0; i < (uint)(length - 4); i++) sum++; return sum; }", "(uint)(length - 4) wraps to a huge bound when length < 4", "leave before the loop when length < 4")]
    [InlineData("bool Run(int width, int height, long limit) => width * height > limit;", "width * height can overflow int before it meets the long", "(long)width * height")]
    public void Findings_ForAThreadOrRangeSlip_NameTheMoment(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("int? _size; int Size() => _size ??= 4;")]
    [InlineData("static string? _name; static string Name() => _name ??= \"a\";")]
    [InlineData("static readonly object Gate = new(); static int? _size; static int Size() { lock (Gate) { return _size ??= 4; } }")]
    [InlineData("[ThreadStatic] static int? _size; static int Size() => _size ??= 4;")]
    [InlineData("readonly Dictionary<string, int> _table = []; void Run(string key) { _table.Remove(key); _table.Add(key, 1); }")]
    [InlineData("static readonly Dictionary<string, int> Table = []; void Run(string key, string other) { Table.Remove(key); Table.Add(other, 1); }")]
    [InlineData("void Run(Process process) { var text = new StringBuilder(); var errors = new StringBuilder(); process.OutputDataReceived += (_, line) => text.AppendLine(line.Data); process.ErrorDataReceived += (_, line) => errors.AppendLine(line.Data); }")]
    [InlineData("void Run(Process process) { var text = new StringBuilder(); process.OutputDataReceived += (_, line) => { lock (text) text.AppendLine(line.Data); }; process.ErrorDataReceived += (_, line) => { lock (text) text.AppendLine(line.Data); }; }")]
    [InlineData("int Run(int length) { if (length < 4) return 0; var sum = 0; for (uint i = 0; i < (uint)(length - 4); i++) sum++; return sum; }")]
    [InlineData("int Run(string text) { var at = 0; while ((uint)(text[at] - '0') <= 9) at++; return at; }")]
    [InlineData("bool Run(int width, long limit) => width * 2 > limit;")]
    [InlineData("bool Run(int width, int height, long limit) => (long)width * height > limit;")]
    [InlineData("bool Run(int width, int height, long limit) => checked(width * height) > limit;")]
    [InlineData("bool Run(byte width, byte height, long limit) => width * height > limit;")]
    [InlineData("bool Run(int width, int height, int limit) => width * height > limit;")]
    public void Findings_ForAGuardedOrBoundedValue_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("bool Run(string text) => text.Length != text.Length;", "both sides of != are text.Length", "compare with the other value")]
    [InlineData("bool Run(string text) => text.Length > 1 && (text.Length > 1);", "both sides of && are text.Length > 1", "test the other value, or drop the repeat")]
    [InlineData("sealed class Box { public int Width { get; init; } public int Height { get; init; } public bool Equals(Box other) => Width == other.Width && Height == other.Width; }", "Equals compares Height with other.Width", "compare Height with other.Height")]
    [InlineData("int X; int Y; record Spot(int X, int Y); void Run(Spot spot) { X = spot.X; Y = spot.X; }", "X and Y both get spot.X", "Y = spot.Y")]
    [InlineData("class Spot { public int X; public int Y; } Spot Run(Spot spot) => new Spot { X = spot.Y, Y = spot.Y };", "X and Y both get spot.Y", "X = spot.X")]
    [InlineData("sealed class Key { public string Name = \"\"; public int Size; public override bool Equals(object? obj) => obj is Key other && Name == other.Name; public override int GetHashCode() => HashCode.Combine(Name, Size); }", "GetHashCode reads Size, which Equals ignores", "leave Size out of GetHashCode, or compare it in Equals")]
    [InlineData("void Resize(int width, int height) { } void Run(int width, int height) => Resize(height, width);", "height is passed as width and width as height", "swap height and width")]
    [InlineData("record Box(int Width, int Height); Box Run(Box box) => new Box(box.Height, box.Width);", "box.Height is passed as Width and box.Width as Height", "swap box.Height and box.Width")]
    public void Findings_ForTheWrongNameOfAPair_NameBoth(string member, string measured, string fix) => AssertFinding(member, measured, fix);

    [Theory]
    [InlineData("bool Run(double value) => value != value;")]
    [InlineData("bool Run<T>(T value) where T : INumber<T> => value != value;")]
    [InlineData("int Next() => 1; bool Run() => Next() == Next();")]
    [InlineData("struct Money { public static bool operator ==(Money left, Money right) => true; public static bool operator !=(Money left, Money right) => false; public override bool Equals(object? obj) => true; public override int GetHashCode() => 0; } bool Run(Money money) => money == money;")]
    [InlineData("sealed class Edge { public int From { get; init; } public int To { get; init; } public bool Equals(Edge other) => (From == other.From && To == other.To) || (From == other.To && To == other.From); }")]
    [InlineData("sealed class Box { readonly int _width = 1; public int Width => _width; public bool Equals(Box other) => _width == other.Width; }")]
    [InlineData("record Rect(int Across); sealed class Box { public int Width { get; init; } public bool Equals(Rect other) => Width == other.Across; }")]
    [InlineData("int X; int Y; void Run(int size) { X = size; Y = size; }")]
    [InlineData("int X; int Y; record Spot(int X, int Y); void Run(Spot spot) { X = spot.X; Y = spot.Y; }")]
    [InlineData("int Run(int maxX) { int max; int may; max = maxX; may = maxX; return max + may; }")]
    public void Findings_ForAPairThatIsMeantThatWay_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public string Name = \"\"; public override bool Equals(object? obj) => ReferenceEquals(this, obj) || (obj is Key other && Name == other.Name); public override int GetHashCode() => Name.Length;")]
    [InlineData("readonly List<int> _items = []; public int Count => _items.Count; public override bool Equals(object? obj) => obj is Key other && _items == other._items; public override int GetHashCode() => Count;")]
    [InlineData("public string Name = \"\"; int _code; public override bool Equals(object? obj) => obj is Key other && Name == other.Name; public override int GetHashCode() => _code = Name.Length;")]
    [InlineData("public int Size; static bool Match(Key left, Key? right) => left.Size == right?.Size; public override bool Equals(object? obj) => Match(this, obj as Key); public override int GetHashCode() => Size;")]
    [InlineData("public string Name = \"\"; readonly StringComparer _names = StringComparer.Ordinal; public override bool Equals(object? obj) => obj is Key other && Name == other.Name; public override int GetHashCode() => _names.GetHashCode(Name);")]
    public void Findings_ForAHashThatAgreesWithEquals_AreNone(string members) => AssertSilent("sealed class Key { " + members + " }");

    [Theory]
    [InlineData("void Resize(int width, int height) { } void Run(int width, int height) => Resize(width, height);")]
    [InlineData("void Resize(int width, long height) { } void Run(int height, int width) => Resize(height, width);")]
    [InlineData("void Resize(int width, int height) { } void Rotate(int width, int height) => Resize(height, width);")]
    [InlineData("void Resize(int width, int height) { } void Run(int width, int height) => Resize(height: height, width: width);")]
    [InlineData("int Compare(int older, int newer) => older - newer; int Run(int older, int newer) => Compare(newer, older);")]
    [InlineData("bool Covers(int start, int end) => start < end; bool Run(int start, int end) => Covers(start, end) || Covers(end, start);")]
    [InlineData("int Minus(int x, int y) => x - y; int Run(int x, int y) => Minus(y, x);")]
    [InlineData("""string Run(int width) => string.Format($"{{0,{width}}}", 1);""")]
    [InlineData("""string Run() => string.Format("{0:N2} {{x}}", 1);""")]
    [InlineData("""void Run(string name) => Console.WriteLine($"{name}");""")]
    [InlineData("""void Run() => Console.WriteLine("{");""")]
    [InlineData("""void Run(ILogger logger, Task<int> work) => logger.LogInformation("{Id}", work.Id);""")]
    [InlineData("""async Task Run(ILogger logger, Task<int> work) => logger.LogInformation("{Count}", await work);""")]
    public void Findings_ForArgumentsInTheirPlace_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("""string Run(string name) => string.Format($"Hello {name}", 1);""", "an interpolated string is used as the format, so a brace in a value breaks it", "pass a constant format and the values as arguments, or use the interpolated string on its own")]
    [InlineData("string Run() => string.Format(\"{0\", 1);", "\"{0\" is not a valid composite format", "close each hole as {0}, and write a plain brace as {{ or }}")]
    [InlineData("""void Run(ILogger logger, Task<int> work) => logger.LogInformation("{Count}", work);""", "the log prints the type name of work, not its result", "await work")]
    [InlineData("""void Run(ILogger logger, Task work) => logger.LogInformation("{Work}", work);""", "the log prints the type name of work, not its result", "log what you need from it, such as its Status")]
    public void Findings_ForATextThatPrintsSomethingElse_SayWhat(string member, string measured, string fix) => AssertFinding(member, measured, fix);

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

    private static string Sample(string member) =>
        "using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Numerics; using System.Text; using System.Threading.Tasks; using Microsoft.Extensions.Logging; class Sample { " + member + " }";
}
