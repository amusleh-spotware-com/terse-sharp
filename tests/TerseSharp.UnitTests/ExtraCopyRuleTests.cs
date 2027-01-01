using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ExtraCopyRuleTests
{
    private const string Grows = "copies all of text on every round of the loop";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.ExtraCopy);

    [Theory]
    [InlineData("string Run(ReadOnlySpan<byte> data) => ", "Encoding.UTF8.GetString(data.ToArray())", "copies data into an array only to decode it", "Encoding.UTF8.GetString(data)")]
    [InlineData("string Run(ReadOnlyMemory<byte> data) => ", "Encoding.UTF8.GetString(data.ToArray())", "copies data into an array only to decode it", "Encoding.UTF8.GetString(data.Span)")]
    [InlineData("Stream Run(ReadOnlyMemory<byte> data) => ", "new MemoryStream(data.ToArray())", "copies data into an array only to read it as a stream", "new ReadOnlyMemoryStream(data)")]
    [InlineData("Stream Run(string text) => ", "new MemoryStream(Encoding.UTF8.GetBytes(text))", "encodes all of text into an array only to read it as a stream", "new StringStream(text, Encoding.UTF8)")]
    [InlineData("string Run(byte[] data) => ", "Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_').TrimEnd('=')", "rewrites Base64 text into its URL form with three more strings", "Base64Url.EncodeToString(data)")]
    [InlineData("string Run(byte[] data) => ", "Convert.ToBase64String(data).Replace(\"=\", \"\").Replace(\"/\", \"_\").Replace(\"+\", \"-\")", "rewrites Base64 text into its URL form with three more strings", "Base64Url.EncodeToString(data)")]
    public void Findings_ForAValueBuiltTwice_NamesAReplacementThatCompiles(string head, string code, string measured, string fix)
    {
        var source = Class(head + code + ";");
        var finding = Assert.Single(Probe.Findings(source));

        Assert.Empty(Probe.Errors(source));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
        Assert.Empty(Probe.Errors(Class(head + fix + ";")));
    }

    [Theory]
    [InlineData("void Run(StringBuilder builder, string a, int b) => builder.Append(a + \", \" + b);", "joins a + \", \" + b into a string before appending it", "Append(a).Append(\", \").Append(b)")]
    [InlineData("void Run(StringBuilder builder, int a, int b, string c) => builder.Append(a + b + c);", "joins a + b + c into a string before appending it", "Append(a + b).Append(c)")]
    [InlineData("void Run(StringBuilder builder, int a) => builder.Append(a.ToString());", "builds the string a.ToString() only to append it", "Append(a)")]
    [InlineData("void Run(Stream target) => target.Write(Encoding.UTF8.GetBytes(\"abc\"));", "encodes the literal \"abc\" on every call", "\"abc\"u8")]
    [InlineData("byte[] Run() => SHA256.HashData(Encoding.UTF8.GetBytes(\"abc\"));", "encodes the literal \"abc\" on every call", "\"abc\"u8")]
    [InlineData("void Run(StringBuilder builder, byte[] data) { foreach (var item in data) builder.Append(item.ToString(\"x2\")); }", "formats data as text one byte at a time", "Convert.ToHexStringLower(data) instead of the loop")]
    [InlineData("string Run(byte[] data) { var text = \"\"; foreach (var item in data) { text += item.ToString(\"X2\"); } return text; }", "formats data as text one byte at a time", "Convert.ToHexString(data) instead of the loop")]
    [InlineData("int Run(ReadOnlyMemory<byte> data) { using var stream = new MemoryStream(data.ToArray()); return stream.ReadByte(); }", "copies data into an array only to read it as a stream", "new ReadOnlyMemoryStream(data)")]
    public void Findings_ForAnArgumentOrALoop_NamesTheDirectForm(string member, string measured, string fix)
    {
        var finding = Assert.Single(Probe.Findings(Class(member)));

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("string Run(string[] rows) { var text = \"\"; foreach (var row in rows) text += row; return text; }", "Append(row)")]
    [InlineData("string Run(string[] rows) { var text = \"\"; foreach (var row in rows) { if (text.Length > 0) { text += row + ';'; } } return text; }", "Append(row).Append(';')")]
    [InlineData("string text = \"\"; void Run(int count) { for (var i = 0; i < count; i++) text += i; }", "Append(i)")]
    public void Findings_ForTextGrownInALoop_OffersABuilder(string member, string append)
    {
        var finding = Assert.Single(Probe.Findings(Class(member)));

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal((Grows, "declare a StringBuilder before the loop, call builder." + append + " here, and builder.ToString() after the loop"), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("string Run(string text) { for (var at = text.IndexOf('-'); at >= 0; at = text.IndexOf('-')) text = text.Remove(at, 1); return text; }")]
    [InlineData("string Run(string text) { while (text.Length % 3 != 0) { text = text.Insert(0, \"0\"); } return text; }")]
    [InlineData("string Run(string text, int rounds) { while (rounds-- > 0) { var first = text[0]; text = text.Remove(0, 1); text += first; } return text; }")]
    public void Findings_ForTextCutOrWidenedInALoop_OfferOnePass(string member)
    {
        var finding = Assert.Single(Probe.Findings(Class(member)));

        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal((Grows, "walk text once, and append each part that stays to a StringBuilder declared before the loop"), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("string Run(string text) { text = text.Remove(1); return text; }")]
    [InlineData("string Run(string text) { foreach (var at in new[] { 1, 2 }) { if (at < text.Length) { text = text.Remove(at); break; } } return text; }")]
    [InlineData("void Run(string[] rows) { foreach (var row in rows) { var text = row; text = text.Remove(1); Console.Write(text); } }")]
    [InlineData("void Run(string[] rows, string text) { foreach (var row in rows) { text = row.Remove(1); Console.Write(text); } }")]
    [InlineData("void Run(TextReader reader) { string? line; while ((line = reader.ReadLine()) is not null) { if (line.Length > 1) line = line.Remove(0, 1); Console.Write(line); } }")]
    [InlineData("string Run(string[] rows) { var text = \"\"; if (rows.Length > 0) text += rows[0]; return text; }")]
    [InlineData("void Run(string[] rows) { foreach (var row in rows) { var text = row; text += \";\"; Console.Write(text); } }")]
    [InlineData("string Run(string[] rows) { var text = \"\"; foreach (var row in rows) { if (row.Length > 3) { text += row; break; } } return text; }")]
    [InlineData("void Run(string[] rows) { var text = \"\"; foreach (var row in rows) { text = row; text += \";\"; } Console.Write(text); }")]
    [InlineData("int Run(int[] rows) { var sum = 0; foreach (var row in rows) sum += row; return sum; }")]
    [InlineData("string Text { get; set; } = \"\"; void Run(string[] rows) { foreach (var row in rows) Text += row; }")]
    [InlineData("void Run(StringBuilder builder, string a) => builder.Append($\"{a};\");")]
    [InlineData("void Run(StringBuilder builder) => builder.Append(\"a\" + \"b\");")]
    [InlineData("void Run(StringBuilder builder, int a, int b) => builder.Append(a + b);")]
    [InlineData("void Run(StringBuilder builder, string a, char[] b) => builder.Append(a + b);")]
    [InlineData("void Run(StringBuilder builder, Guid a) => builder.Append(a.ToString());")]
    [InlineData("void Run(StringBuilder builder, int a) => builder.Append(a.ToString(\"N0\"));")]
    [InlineData("byte[] Run() => Encoding.UTF8.GetBytes(\"abc\");")]
    [InlineData("void Run(Stream target) => target.Write(Encoding.ASCII.GetBytes(\"abc\"));")]
    [InlineData("void Run(Stream target, string text) => target.Write(Encoding.UTF8.GetBytes(text));")]
    [InlineData("string Run(List<byte> data) => Encoding.UTF8.GetString(data.ToArray());")]
    [InlineData("MemoryStream Run(ReadOnlyMemory<byte> data) => new MemoryStream(data.ToArray());")]
    [InlineData("void Run(ReadOnlyMemory<byte> data) { var stream = new MemoryStream(data.ToArray()); stream.WriteByte(1); }")]
    [InlineData("void Run(string text) { using Stream stream = new MemoryStream(Encoding.UTF8.GetBytes(text)); stream.Position = 1; }")]
    [InlineData("Stream Run(byte[] data) => new MemoryStream(data);")]
    [InlineData("void Run(StringBuilder builder, byte[] data) { foreach (var item in data) { builder.Append(item.ToString(\"x2\")); builder.Append('-'); } }")]
    [InlineData("void Run(StringBuilder builder, int[] data) { foreach (var item in data) builder.Append(item.ToString(\"x2\")); }")]
    [InlineData("string Run(byte[] data) => Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_');")]
    [InlineData("string Run(byte[] data) => Convert.ToBase64String(data).TrimEnd('=');")]
    public void Findings_ForAValueBuiltOnceOrNeeded_IsSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    [Fact]
    public void Findings_BeforeUtf8Literals_DoNotOfferOne()
    {
        const string Member = "void Run(Stream target) => target.Write(Encoding.UTF8.GetBytes(\"abc\"));";

        Assert.Empty((Probe with { Language = Microsoft.CodeAnalysis.CSharp.LanguageVersion.CSharp10 }).Measured(Class(Member)));
    }

    private static string Class(string members) =>
        "using System; using System.Buffers.Text; using System.Collections.Generic; using System.IO; using System.Security.Cryptography; using System.Text; public class Sample { " + members + " }";
}
