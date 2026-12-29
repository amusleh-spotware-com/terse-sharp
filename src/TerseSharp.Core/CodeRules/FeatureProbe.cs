using System.Collections.Concurrent;
using System.Collections.Frozen;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace TerseSharp.Core.CodeRules;

internal enum LanguageFeature
{
    ReadOnlyStruct,
    PropertyPattern,
    SwitchExpression,
    UsingDeclaration,
    RelationalPattern,
    Record,
    InitAccessor,
    StaticLambda,
    RecordStruct,
    ListPattern,
    RequiredMember,
    Utf8Literal,
    PrimaryConstructor,
    CollectionExpression,
    LockType,
    ParamsSpan,
    FieldKeyword,
    ExtensionMember,
    NullConditionalAssignment,
    CollectionArguments,
    ClosedType,
    Union,
}

internal static class FeatureProbe
{
    private static readonly ConcurrentDictionary<(string Assembly, LanguageVersion Version, LanguageFeature Feature), bool> Answers = new();

    private static readonly FrozenDictionary<LanguageFeature, string> Samples = new Dictionary<LanguageFeature, string>
    {
        [LanguageFeature.ReadOnlyStruct] = "readonly struct Probe { }",
        [LanguageFeature.PropertyPattern] = "class Probe { bool Test(string text) => text is { Length: 1 }; }",
        [LanguageFeature.SwitchExpression] = "class Probe { int Test(int value) => value switch { 1 => 2, _ => 3 }; }",
        [LanguageFeature.UsingDeclaration] = "class Probe { void Test() { using var stream = new System.IO.MemoryStream(); } }",
        [LanguageFeature.RelationalPattern] = "class Probe { bool Test(int value) => value is >= 1 and not 3; }",
        [LanguageFeature.Record] = "record Probe(int Value);",
        [LanguageFeature.InitAccessor] = "class Probe { public int Value { get; init; } }",
        [LanguageFeature.StaticLambda] = "class Probe { System.Func<int> Test() => static () => 1; }",
        [LanguageFeature.RecordStruct] = "readonly record struct Probe(int Value);",
        [LanguageFeature.ListPattern] = "class Probe { bool Test(int[] values) => values is [1, ..]; }",
        [LanguageFeature.RequiredMember] = "class Probe { public required int Value { get; set; } }",
        [LanguageFeature.Utf8Literal] = "class Probe { System.ReadOnlySpan<byte> Test() => \"a\"u8; }",
        [LanguageFeature.PrimaryConstructor] = "class Probe(int value) { int Test() => value; }",
        [LanguageFeature.CollectionExpression] = "class Probe { int[] Test() => [1]; }",
        [LanguageFeature.LockType] = "class Probe { readonly System.Threading.Lock gate = new System.Threading.Lock(); void Test() { lock (gate) { } } }",
        [LanguageFeature.ParamsSpan] = "class Probe { void Test(params System.ReadOnlySpan<int> values) { } }",
        [LanguageFeature.FieldKeyword] = "class Probe { public int Value { get; set => field = value; } }",
        [LanguageFeature.ExtensionMember] = "static class Probe { extension(string text) { public int Size => text.Length; } }",
        [LanguageFeature.NullConditionalAssignment] = "class Probe { int value; void Test(Probe other) { other?.value = 1; } }",
        [LanguageFeature.CollectionArguments] = "class Probe { System.Collections.Generic.List<int> Test() => [with(4)]; }",
        [LanguageFeature.ClosedType] = "closed record Probe; sealed record Case : Probe;",
        [LanguageFeature.Union] = "sealed class First { } sealed class Second { } union Probe(First, Second);",
    }.ToFrozenDictionary();

    public static bool Compiles(Compilation compilation, LanguageFeature feature) =>
        compilation is CSharpCompilation typed
        && Answers.GetOrAdd((Identity(typed), typed.LanguageVersion, feature), static (key, held) => Test(held, key.Feature), typed);

    private static string Identity(CSharpCompilation compilation) =>
        string.Create(CultureInfo.InvariantCulture, $"{compilation.AssemblyName}|{compilation.ObjectType.ContainingAssembly?.Identity}|{compilation.ExternalReferences.Length}");

    private static bool Test(CSharpCompilation compilation, LanguageFeature feature)
    {
        var options = compilation.SyntaxTrees is [var first, ..] ? first.Options as CSharpParseOptions : null;
        var tree = CSharpSyntaxTree.ParseText("namespace TerseFeatureProbe { " + Samples[feature] + " }", options);

        return !compilation.AddSyntaxTrees(tree)
            .GetSemanticModel(tree)
            .GetDiagnostics()
            .Any(static diagnostic => diagnostic.DefaultSeverity is DiagnosticSeverity.Error);
    }
}
