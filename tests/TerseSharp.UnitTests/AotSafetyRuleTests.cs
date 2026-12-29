using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class AotSafetyRuleTests
{
    private const string Usings = """
        using System;
        using System.Diagnostics.CodeAnalysis;
        using System.IO;
        using System.Linq.Expressions;
        using System.Reflection;
        using System.Runtime.CompilerServices;
        using System.Text.Json;
        using Microsoft.Extensions.DependencyInjection;
        using Stub;

        """;

    private const string Stubs = """
        using System;
        using System.Collections.Generic;
        using System.Text.Json;
        using System.Text.Json.Serialization;
        using System.Text.Json.Serialization.Metadata;
        namespace Stub
        {
            public sealed record Line(string Text);
            public sealed record Order(string Name, List<Line> Lines);
            public sealed record Invoice(string Name);
            public sealed class Query { public string Location => ""; public Func<int> Compile() => () => 1; public string GetType(string name) => name; }
            [JsonSerializable(typeof(Order))]
            public sealed class ShopContext : JsonSerializerContext
            {
                public ShopContext() : base(null) { }
                public static ShopContext Default { get; } = new();
                protected override JsonSerializerOptions? GeneratedSerializerOptions => null;
                public override JsonTypeInfo? GetTypeInfo(Type type) => null;
            }
        }
        namespace Dapper { public static class SqlMapper { } }
        namespace Microsoft.Extensions.DependencyInjection { public sealed class MediatRServiceConfiguration { public MediatRServiceConfiguration RegisterServicesFromAssembly(System.Reflection.Assembly assembly) => this; } }
        """;

    private const string Aot = "EnableAotAnalyzer";

    private const string Trimmed = "EnableTrimAnalyzer";

    private const string SingleFile = "EnableSingleFileAnalyzer";

    private const string TypeMap = "a switch or a dictionary from the name to typeof(T)";

    private const string MemberMap = "a switch or a dictionary from the name to a delegate that uses the member";

    private const string LocationRead = "sealed class Sample { string Where() => typeof(Sample).Assembly.Location; }";

    private const string CompileCall = "sealed class Sample { Func<int> Build(Expression<Func<int>> body) => body.Compile(); }";

    private const string TypeLookup = "sealed class Sample { Type? Find(string name) => Type.GetType(name); }";

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "terse-publish-probe");

    private static readonly PolicyOptions Options = PolicySettings.Parse("""{"policy":{}}""") with
    {
        Rules = PolicyRules.All.ToFrozenDictionary(
            static info => info.Rule,
            static info => new PolicyLimit(info.Rule is PolicyRule.AotSafety ? PolicyAction.Reject : PolicyAction.Off, info.Default)),
    };

    [Theory]
    [InlineData("#pragma warning disable IL2026\nsealed class Sample { }", "hides IL2026 with a pragma, and publishing reports it again", "fix IL2026, or put [UnconditionalSuppressMessage] with a Justification on the one member")]
    [InlineData("sealed class Sample { [SuppressMessage(\"Trimming\", \"IL2070:Unknown\", Justification = \"kept\")] void Run() { } }", "hides IL2070 with [SuppressMessage], and publishing reports it again", "fix IL2070, or put [UnconditionalSuppressMessage] with a Justification on the one member")]
    [InlineData("sealed class Sample { [UnconditionalSuppressMessage(\"AOT\", \"IL3050\")] void Run() { } }", "hides IL3050 with no Justification", "add Justification = \"...\" that says why the published app still works")]
    [InlineData("sealed class Sample { [UnconditionalSuppressMessage(\"AOT\", \"IL3050\", Justification = \"\")] void Run() { } }", "hides IL3050 with no Justification", "add Justification = \"...\" that says why the published app still works")]
    public Task Findings_ForAHiddenPublishWarning_SayThatItComesBack(string source, string measured, string fix) => AssertFoundAsync(source, measured, fix);

    [Theory]
    [InlineData("#pragma warning disable CS0168\nsealed class Sample { }")]
    [InlineData("#pragma warning restore IL2026\nsealed class Sample { }")]
    [InlineData("sealed class Sample { [SuppressMessage(\"Usage\", \"CA2200\")] void Run() { } }")]
    [InlineData("sealed class Sample { [UnconditionalSuppressMessage(\"AOT\", \"IL3050\", Justification = \"the type is kept\")] void Run() { } }")]
    [InlineData("#pragma warning disable IL2026\nsealed class Sample { object? Pick() => JsonSerializer.IsReflectionEnabledByDefault ? Make() : null; object Make() => new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(); }")]
    [InlineData("sealed class Sample { object? Pick() => RuntimeFeature.IsDynamicCodeSupported ? Make() : null; [SuppressMessage(\"AOT\", \"IL3050\", Justification = \"checked\")] object Make() => new(); }")]
    public Task Findings_ForAWarningPublishingDoesNotRepeat_AreEmpty(string source) => AssertSilentAsync(source);

    [Theory]
    [InlineData(TypeLookup, "Type.GetType(name)", TypeMap)]
    [InlineData("sealed class Sample { Type? Find(Assembly assembly, string name) => assembly.GetType(\"A.\" + name); }", "assembly.GetType(\"A.\" + name)", TypeMap)]
    [InlineData("sealed class Sample { object? Read(object item, string name) => item.GetType().GetProperty(name)?.GetValue(item); }", "item.GetType().GetProperty(name)", MemberMap)]
    [InlineData("sealed class Sample { MethodInfo? Find(Type type, string name) => type.GetMethod(name); }", "type.GetMethod(name)", MemberMap)]
    public Task Findings_ForReflectionByAComputedName_OfferAMap(string source, string call, string fix) =>
        AssertFoundAsync(source, call + " uses a name that publishing cannot see, so its target may be removed", fix);

    [Theory]
    [InlineData("sealed class Sample { Type? Find() => Type.GetType(\"System.String\"); }")]
    [InlineData("sealed class Sample { Type? Find() { var name = \"System.String\"; return Type.GetType(name); } }")]
    [InlineData("sealed class Sample { Type? Find([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.All)] string name) => Type.GetType(name); }")]
    [InlineData("sealed class Sample { PropertyInfo? Find(string name) => typeof(Sample).GetProperty(name); }")]
    [InlineData("sealed class Sample { PropertyInfo? Find([DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] Type type, string name) => type.GetProperty(name); }")]
    [InlineData("sealed class Sample { [RequiresUnreferencedCode(\"reads any type\")] Type? Find(string name) => Type.GetType(name); }")]
    [InlineData("sealed class Sample { JsonElement Read(JsonElement element, string name) => element.GetProperty(name); }")]
    [InlineData("sealed class Sample { string Read(Query query, string name) => query.GetType(name); }")]
    public Task Findings_ForReflectionThatPublishingCanFollow_AreEmpty(string source) => AssertSilentAsync(source);

    [Theory]
    [InlineData("sealed class Sample { object Add(dynamic left, dynamic right) => left + right * 2; }", "left + right * 2")]
    [InlineData("sealed class Sample { object Half(dynamic value) => value / 2; }", "value / 2")]
    public Task Findings_ForArithmeticOnDynamic_AskForANumberType(string source, string sum) =>
        AssertFoundAsync(source, sum + " computes with dynamic values, which native AOT cannot do", "declare the operands with a number type instead of dynamic");

    [Theory]
    [InlineData("sealed class Sample { object Keep(dynamic value) => value; int Add(int left, int right) => left + right; }")]
    [InlineData("sealed class Sample { string Show(dynamic value) => \"a\" + value; }")]
    public Task Findings_ForDynamicWithoutArithmetic_AreEmpty(string source) => AssertSilentAsync(source);

    [Fact]
    public Task Findings_ForATypeTheJsonContextDoesNotHold_NameTheAttribute() => AssertFoundAsync(
        "sealed class Sample { string Write(Invoice item) => JsonSerializer.Serialize(item, typeof(Invoice), ShopContext.Default); }",
        "ShopContext does not hold Invoice, so this call throws",
        "[JsonSerializable(typeof(Invoice))] above class ShopContext");

    [Theory]
    [InlineData("sealed class Sample { string Write(Order item) => JsonSerializer.Serialize(item, typeof(Order), ShopContext.Default); }")]
    [InlineData("sealed class Sample { string Write(Line item) => JsonSerializer.Serialize(item, typeof(Line), ShopContext.Default); }")]
    [InlineData("sealed class Sample { string Write(Invoice item, System.Text.Json.Serialization.JsonSerializerContext any) => JsonSerializer.Serialize(item, typeof(Invoice), any); }")]
    public Task Findings_ForATypeTheJsonContextMayHold_AreEmpty(string source) => AssertSilentAsync(source);

    [Fact]
    public Task Findings_ForAnAssemblyLocation_OfferTheBaseDirectory() => AssertFoundAsync(
        LocationRead,
        "typeof(Sample).Assembly.Location is empty in a single-file or native AOT app",
        "AppContext.BaseDirectory for the folder of the app, or Environment.ProcessPath for its file");

    [Theory]
    [InlineData("sealed class Sample { string Where(Assembly assembly) => assembly.Location is { Length: > 0 } path ? path : AppContext.BaseDirectory; }")]
    [InlineData("sealed class Sample { string Where(Query query) => query.Location; }")]
    [InlineData("sealed class Sample { Func<int> Build(Expression<Func<int>> body) => body.Compile(true); }")]
    [InlineData("sealed class Sample { Func<int> Build(Expression<Func<int>> body) => RuntimeFeature.IsDynamicCodeSupported ? body.Compile() : () => 1; }")]
    [InlineData("sealed class Sample { Func<int> Build(Query query) => query.Compile(); }")]
    public Task Findings_ForAMemberThatStillWorks_AreEmpty(string source) => AssertSilentAsync(source);

    [Theory]
    [InlineData(CompileCall, "body.Compile() is interpreted under native AOT, which is slow", "write the delegate in code, or make it with a source generator")]
    [InlineData("sealed class Sample { void Add(MediatRServiceConfiguration setup) => setup.RegisterServicesFromAssembly(typeof(Sample).Assembly); }", "MediatR searches the assembly for handlers, and publishing may remove them", "register each handler by its type")]
    [InlineData("using Dapper;\nsealed class Sample { }", "Dapper maps rows with code it makes at run time", "add Dapper.AOT and [module: DapperAot], or read the rows with a DbDataReader")]
    public async Task Findings_ForAShapeThatMayWork_OnlyWarn(string source, string measured, string fix)
    {
        var finding = Assert.Single(await FindingsAsync(source, Aot));

        Assert.Equal(PolicyAction.Warn, finding.Action);
        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    [Fact]
    public Task Findings_ForDapperWithItsGenerator_AreEmpty() =>
        AssertSilentAsync("using Dapper;\nnamespace Dapper { public sealed class DapperAotAttribute : Attribute { } }");

    [Theory]
    [InlineData(LocationRead, SingleFile, 1)]
    [InlineData(LocationRead, Trimmed, 0)]
    [InlineData(TypeLookup, Trimmed, 1)]
    [InlineData(TypeLookup, SingleFile, 0)]
    [InlineData(CompileCall, Trimmed, 0)]
    [InlineData(LocationRead, "EnableNETAnalyzers", 0)]
    [InlineData(TypeLookup, "EnableNETAnalyzers", 0)]
    public async Task Findings_FollowWhatTheProjectPublishes(string source, string property, int count) =>
        Assert.Equal(count, (await FindingsAsync(source, property)).Count);

    private static async Task AssertFoundAsync(string source, string measured, string fix)
    {
        var finding = Assert.Single(await FindingsAsync(source, Aot));

        Assert.Equal(PolicyAction.Reject, finding.Action);
        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    private static async Task AssertSilentAsync(string source) => Assert.Empty(await FindingsAsync(source, Aot));

    private static async Task<IReadOnlyList<PolicyFinding>> FindingsAsync(string source, string property)
    {
        using var workspace = new AdhocWorkspace();

        var document = Sample(Configured(workspace, property), Usings + source);
        var compilation = await document.Project.GetCompilationAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(compilation);
        Assert.DoesNotContain(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error);

        var scan = await PolicyScan.OfAsync(new PolicyTarget(document.Project.Solution, [document.Id], Root), Options, TestContext.Current.CancellationToken);

        Assert.Empty(scan.Notes);

        return scan.Findings;
    }

    private static Project Configured(AdhocWorkspace workspace, string property)
    {
        var project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Default,
            "Sample",
            "Sample",
            LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
            parseOptions: new CSharpParseOptions(LanguageVersion.Preview),
            metadataReferences: [.. new CodeRuleProbe(PolicyRule.AotSafety).References, MetadataReference.CreateFromFile(typeof(Microsoft.CSharp.RuntimeBinder.Binder).Assembly.Location)]));
        var settings = SourceText.From("is_global = true\nbuild_property." + property + " = true\n");

        return project.Solution
            .AddAnalyzerConfigDocument(DocumentId.CreateNewId(project.Id), ".globalconfig", settings, filePath: Path.Combine(Root, ".globalconfig"))
            .GetProject(project.Id)!;
    }

    private static Document Sample(Project project, string source) => project
        .AddDocument("Stubs.cs", Stubs, filePath: Path.Combine(Root, "Stubs.cs"))
        .Project
        .AddDocument("Sample.cs", source, filePath: Path.Combine(Root, "Sample.cs"));
}
