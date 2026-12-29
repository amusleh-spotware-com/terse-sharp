using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class ResourceLimitsRuleTests
{
    private const string Filled = " removes the limit, so one caller can fill the memory or the disk";

    private const string Marked = "[RequestSizeLimit(100 * 1024 * 1024)] with the largest size you expect";

    private static readonly CodeRuleProbe Probe = new(PolicyRule.ResourceLimits) { Others = [WebStubs.Types] };

    [Theory]
    [InlineData("void Set(KestrelServerLimits limits) => limits.MaxRequestBodySize = null;", "MaxRequestBodySize = null" + Filled, "set the largest size you expect, such as MaxRequestBodySize = 100 * 1024 * 1024")]
    [InlineData("void Set(FormOptions form) => form.MultipartBodyLengthLimit = long.MaxValue;", "MultipartBodyLengthLimit = long.MaxValue" + Filled, "set the largest size you expect, such as MultipartBodyLengthLimit = 100 * 1024 * 1024")]
    [InlineData("[RequestFormLimits(MultipartBodyLengthLimit = long.MaxValue)] public void Run() { }", "MultipartBodyLengthLimit = long.MaxValue" + Filled, "set the largest size you expect, such as MultipartBodyLengthLimit = 100 * 1024 * 1024")]
    [InlineData("JsonSerializerOptions Set() => new JsonSerializerOptions { MaxDepth = int.MaxValue };", "MaxDepth = int.MaxValue removes the limit, so deeply nested JSON can overflow the stack", "leave MaxDepth out, which allows 64 levels, or set the depth you expect")]
    [InlineData("[DisableRequestSizeLimit] public void Run() { }", "DisableRequestSizeLimit" + Filled, Marked)]
    [InlineData("[RequestSizeLimit(long.MaxValue)] public void Run() { }", "RequestSizeLimit(long.MaxValue)" + Filled, Marked)]
    public void Findings_ForALimitThatIsRemoved_AskForASize(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("void Set(KestrelServerLimits limits) => limits.MaxRequestBodySize = 50_000_000;")]
    [InlineData("void Set(KestrelServerLimits limits, long? size) => limits.MaxRequestBodySize = size;")]
    [InlineData("void Set(KestrelServerLimits limits) { if (environment.IsDevelopment()) limits.MaxRequestBodySize = null; }")]
    [InlineData("JsonSerializerOptions Set() => new JsonSerializerOptions { MaxDepth = 128 };")]
    [InlineData("void Set(ScanOptions options) => options.MaxDepth = null;")]
    [InlineData("[RequestSizeLimit(50_000_000)] public void Run() { }")]
    public void Findings_ForALimitThatIsSet_AreNone(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public void Run(IFormFile file) { using var archive = new ZipArchive(file.OpenReadStream()); archive.ExtractToDirectory(\"out\"); }", "file.OpenReadStream()")]
    [InlineData("public void Run(IFormFile file) { using var upload = file.OpenReadStream(); using var archive = new ZipArchive(upload); archive.ExtractToDirectory(\"out\"); }", "upload")]
    [InlineData("public void Run(IFormFile file) { if (file.Length > 1000) return; ZipFile.ExtractToDirectory(file.OpenReadStream(), \"out\"); }", "file.OpenReadStream()")]
    [InlineData("public async Task<string> Run() { using var plain = new GZipStream(Request.Body, CompressionMode.Decompress); using var reader = new StreamReader(plain); return await reader.ReadToEndAsync(); }", "Request.Body")]
    public void Findings_ForAnUploadUnpackedWhole_AskForACount(string member, string packed) => AssertFound(
        member,
        "unpacks " + packed + " with no limit, so a small upload can grow until the memory or the disk is full",
        "count the bytes while you copy and stop above the size you accept");

    [Theory]
    [InlineData("public void Run() { using var archive = new ZipArchive(File.OpenRead(\"a.zip\")); archive.ExtractToDirectory(\"out\"); }")]
    [InlineData("public int Run(IFormFile file) { using var archive = new ZipArchive(file.OpenReadStream()); return archive.Entries.Count; }")]
    [InlineData("public async Task Run(IFormFile file, Stream target) { using var archive = new ZipArchive(file.OpenReadStream()); await file.CopyToAsync(target); }")]
    [InlineData("public void Run(IFormFile file) { using var archive = new ZipArchive(file.OpenReadStream()); if (archive.Entries.Sum(entry => entry.Length) > 1000) return; archive.ExtractToDirectory(\"out\"); }")]
    [InlineData("public async Task<string> Run() { using var reader = new StreamReader(Request.Body); return await reader.ReadToEndAsync(); }")]
    [InlineData("public Task<string> Run() => client.GetStringAsync(\"https://shop.test\");")]
    [InlineData("public void Run() { void Read(Stream body) { var upload = body; using var archive = new ZipArchive(upload); archive.ExtractToDirectory(\"out\"); } void Send(Stream upload) { var body = upload; body.Flush(); } Read(Stream.Null); Send(Stream.Null); }")]
    public void Findings_ForAReadThatIsBounded_AreNone(string member) => AssertSilent(member);

    [Fact]
    public void Findings_ForAStreamMadeFromItself_End() =>
        Assert.Empty(Probe.Measured(WebStubs.Controller("public void Run() { Stream packed = packed; using var archive = new ZipArchive(packed); archive.ExtractToDirectory(\"out\"); }")));

    [Fact]
    public void Judge_InATestProject_LeavesTheShapesAlone()
    {
        using var workspace = new AdhocWorkspace();

        var tests = workspace.AddProject("Sample.Tests", LanguageNames.CSharp).AddMetadataReference(MetadataReference.CreateFromFile(typeof(FactAttribute).Assembly.Location));
        var mark = CSharpSyntaxTree.ParseText("[DisableRequestSizeLimit] class C { }", cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<AttributeSyntax>().Single();
        var rule = ResourceLimitsRule.Rules.Single(static candidate => candidate.Kinds is [SyntaxKind.Attribute]);
        var context = new RuleContext(PolicySettings.Parse("""{"policy":{}}"""), null);

        Assert.Single(rule.Judge(mark, context));
        Assert.Empty(rule.Judge(mark, context with { Project = tests }));
    }

    private static void AssertFound(string member, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(WebStubs.Controller(member)));
        Assert.Equal([(measured, fix)], Probe.Findings(WebStubs.Controller(member)).Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    private static void AssertSilent(string member)
    {
        Assert.Empty(Probe.Errors(WebStubs.Controller(member)));
        Assert.Empty(Probe.Measured(WebStubs.Controller(member)));
    }
}
