using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SourceGeneratorRuleTests
{
    private const string Stubs = """
        using System;
        using System.Collections.Generic;
        using System.Collections.Immutable;
        using Microsoft.CodeAnalysis;
        using Microsoft.CodeAnalysis.CSharp.Syntax;
        namespace Stub
        {
            public static class Feed { public static IncrementalValuesProvider<T> Items<T>() => default; public static IncrementalValueProvider<T> One<T>() => default; }
            public sealed record Plain(string Name);
            public sealed record WithSymbol(INamedTypeSymbol Symbol);
            public sealed record WithItems(string Name, ImmutableArray<string> Items);
            public sealed record WithList(List<string> Names);
            public sealed record Outer(WithItems Inner);
            public sealed record Placed(Location Place);
            public sealed record Noded(ClassDeclarationSyntax Node);
            public sealed record Mixed(ISymbol Symbol, string[] Names);
            public sealed class Bag { public string Name { get; set; } = ""; }
            public sealed class Equal : IEquatable<Equal> { public bool Equals(Equal? other) => other is not null; public override bool Equals(object? other) => other is Equal; public override int GetHashCode() => 0; }
            public readonly struct EqualItems : IEquatable<EqualItems> { readonly ImmutableArray<string> items; public EqualItems(ImmutableArray<string> items) { this.items = items; } public bool Equals(EqualItems other) => items.Length == other.items.Length; public override bool Equals(object? other) => other is EqualItems same && Equals(same); public override int GetHashCode() => 0; }
            public sealed record Wrapped(string Name, EqualItems Items);
        }
        """;

    private const string ReadNames = "read the names you need in the transform and pass a record of strings";

    private const string WrapItems = "wrap the items in a small array type that compares them one by one";

    private static readonly CodeRuleProbe Framework = new(PolicyRule.SourceGenerator);

    private static readonly CodeRuleProbe Probe = Framework with
    {
        Others = [Stubs],
        References = [.. Framework.References, MetadataReference.CreateFromFile(typeof(Compilation).Assembly.Location), MetadataReference.CreateFromFile(typeof(CSharpCompilation).Assembly.Location)],
    };

    [Theory]
    [InlineData("WithSymbol", "WithSymbol.Symbol (a symbol)", ReadNames)]
    [InlineData("WithItems", "WithItems.Items (a collection)", WrapItems)]
    [InlineData("WithList", "WithList.Names (a collection)", WrapItems)]
    [InlineData("Outer", "WithItems.Items (a collection)", WrapItems)]
    [InlineData("Mixed", "Mixed.Symbol (a symbol), Mixed.Names (a collection)", ReadNames + "; " + WrapItems)]
    [InlineData("Placed", "Placed.Place (a location)", "pass the file path, the TextSpan and the LinePositionSpan, and make the Location in the output")]
    [InlineData("Noded", "Noded.Node (a syntax node)", ReadNames)]
    [InlineData("ClassDeclarationSyntax", "ClassDeclarationSyntax (a syntax node)", ReadNames)]
    [InlineData("GeneratorAttributeSyntaxContext", "GeneratorAttributeSyntaxContext (a syntax context)", ReadNames)]
    [InlineData("SemanticModel", "SemanticModel (a semantic model)", ReadNames)]
    [InlineData("Compilation", "Compilation (the whole compilation)", ReadNames)]
    [InlineData("string[]", "string[] (a collection)", WrapItems)]
    [InlineData("Bag", "Bag (a class without value equality)", "make the class a record")]
    [InlineData("(Plain, ImmutableArray<WithSymbol>)", "WithSymbol.Symbol (a symbol)", ReadNames)]
    public void Findings_ForAPipelineValueThatNeverComparesEqual_NameIt(string type, string held, string fix) =>
        AssertFound(Output(type), "the output takes " + held + ", which compares unequal after an edit that did not touch it", fix);

    [Theory]
    [InlineData("Plain")]
    [InlineData("string")]
    [InlineData("int?")]
    [InlineData("(Plain Left, string Right)")]
    [InlineData("ImmutableArray<Plain>")]
    [InlineData("Wrapped")]
    [InlineData("Equal")]
    [InlineData("AdditionalText")]
    [InlineData("(Plain, AnalyzerConfigOptionsProvider)")]
    [InlineData("(Plain, Compilation)")]
    [InlineData("IReadOnlyList<string>")]
    public void Findings_ForAPipelineValueThatComparesEqual_AreEmpty(string type) => AssertSilent(Output(type));

    [Fact]
    public void Findings_ForAPipelineWithItsOwnComparer_AreEmpty() =>
        AssertSilent("context.RegisterSourceOutput(Feed.Items<WithSymbol>().WithComparer(EqualityComparer<WithSymbol>.Default), (output, item) => { });");

    [Theory]
    [InlineData("var both = Feed.Items<Plain>().Combine(context.CompilationProvider);", "context.CompilationProvider")]
    [InlineData("var both = context.CompilationProvider.Combine(Feed.Items<Plain>().Collect());", "context.CompilationProvider")]
    [InlineData("var whole = context.CompilationProvider; var both = Feed.Items<Plain>().Combine(whole);", "whole")]
    public void Findings_ForACombineWithTheCompilation_OfferASelect(string body, string provider) => AssertFound(
        body,
        "combines with the whole compilation, so every edit runs this step again for every item",
        provider + ".Select((compilation, _) => compilation.AssemblyName), with the values you need, then Combine");

    [Theory]
    [InlineData("var both = Feed.Items<Plain>().Combine(context.CompilationProvider.Select((compilation, _) => compilation.AssemblyName));")]
    [InlineData("var both = Feed.Items<Plain>().Combine(context.ParseOptionsProvider);")]
    [InlineData("var path = System.IO.Path.Combine(\"a\", \"b\");")]
    public void Findings_ForACombineWithASmallValue_AreEmpty(string body) => AssertSilent(body);

    [Theory]
    [InlineData("(node, _) => node is ClassDeclarationSyntax { AttributeLists.Count: > 0 }", "(found, _) => \"\"", "looks for an attribute in every file with CreateSyntaxProvider")]
    [InlineData("IsMarked", "(found, _) => \"\"", "looks for an attribute in every file with CreateSyntaxProvider")]
    [InlineData("(node, _) => node is ClassDeclarationSyntax", "(found, _) => ((INamedTypeSymbol)found.SemanticModel.GetDeclaredSymbol(found.Node)!).AllInterfaces.Length", "walks the base types or interfaces of every type again on every edit")]
    [InlineData("(node, _) => node is ClassDeclarationSyntax", "Depth", "walks the base types or interfaces of every type again on every edit")]
    public void Findings_ForASearchThroughEveryFile_OfferTheAttributeLookup(string predicate, string transform, string measured)
    {
        var finding = Assert.Single(FoundIn(Source(Search(predicate, transform), Helpers)));

        Assert.Equal(measured, finding.Measured);
        Assert.EndsWith("context.SyntaxProvider.ForAttributeWithMetadataName(\"Namespace.NameAttribute\", predicate, transform)", finding.Fix, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("(node, _) => node is ClassDeclarationSyntax", "(found, _) => found.Node.SpanStart")]
    [InlineData("(node, _) => node is ClassDeclarationSyntax { AttributeLists.Count: 0 }", "(found, _) => found.Node.SpanStart")]
    [InlineData("(node, _) => node is ClassDeclarationSyntax", "(found, _) => ((INamedTypeSymbol)found.SemanticModel.GetDeclaredSymbol(found.Node)!).BaseType?.Name")]
    public void Findings_ForASearchThatNeedsNoAttribute_AreEmpty(string predicate, string transform) => AssertSilent(Search(predicate, transform));

    [Theory]
    [InlineData("static int count;", "count")]
    [InlineData("string? last;", "last")]
    [InlineData("public string Last { get; set; } = \"\";", "Last")]
    public void Findings_ForStateInAGenerator_NameTheMember(string member, string name) => AssertFound(
        "",
        "the generator keeps " + name + " from one run to the next",
        "pass the value through the pipeline, or make " + name + " readonly when it never changes",
        member);

    [Theory]
    [InlineData("static readonly string Header = \"a\";")]
    [InlineData("const string Header = \"a\";")]
    [InlineData("public string Header { get; } = \"a\";")]
    [InlineData("public string Header { get => \"a\"; set { } }")]
    public void Findings_ForAFixedValueInAGenerator_AreEmpty(string member) => AssertSilent("", member);

    [Fact]
    public void Findings_ForAGeneratorWithoutItsAttribute_NameIt()
    {
        var finding = Assert.Single(FoundIn(Source("", "").Replace("[Generator]", "", StringComparison.Ordinal)));

        Assert.Equal("Sample has no [Generator], so the compiler never runs it", finding.Measured);
        Assert.Equal("[Generator(LanguageNames.CSharp)] above class Sample", finding.Fix);
    }

    [Fact]
    public void Findings_ForAnAbstractGenerator_AreEmpty() =>
        Assert.Empty(FoundIn(Source("", "").Replace("[Generator] public sealed", "public abstract", StringComparison.Ordinal)));

    [Theory]
    [InlineData("context.RegisterSourceOutput(Feed.Items<Plain>(), (output, item) => output.AddSource(\"A.g.cs\", item.Name));")]
    [InlineData("context.RegisterSourceOutput(Feed.Items<Plain>(), Write);")]
    [InlineData("context.RegisterSourceOutput(Feed.Items<Plain>(), (output, item) => Write(output, item));")]
    public void Findings_ForOneHintNameForEveryItem_SayThatItThrows(string body) => AssertFound(
        body,
        "adds \"A.g.cs\" once per item, and the second one throws",
        "put the item in the name: its namespace, a dot, its name and \".g.cs\"",
        "static void Write(SourceProductionContext output, Plain item) => output.AddSource(\"A.g.cs\", item.Name);");

    [Theory]
    [InlineData("type.Name + \".g.cs\"", "type.Name")]
    [InlineData("$\"{type.MetadataName}.g.cs\"", "type.MetadataName")]
    [InlineData("node.Identifier.Text + \".g.cs\"", "node.Identifier.Text")]
    [InlineData("$\"{node.Identifier}.g.cs\"", "node.Identifier")]
    public void Findings_ForAHintNameFromATypeNameAlone_AskForTheNamespace(string hint, string name) => AssertFound(
        "",
        "names the file by " + name + " alone, so two types with one name in two namespaces collide",
        "put the namespace of the type in front of " + name,
        Named(hint));

    [Theory]
    [InlineData("type.ContainingNamespace + \".\" + type.Name + \".g.cs\"")]
    [InlineData("type.ToDisplayString() + \".g.cs\"")]
    [InlineData("item.Name + \".g.cs\"")]
    public void Findings_ForAHintNameThatSaysMore_AreEmpty(string hint) => AssertSilent("", Named(hint));

    [Fact]
    public void Findings_ForOneHintNameForOneValue_AreEmpty() =>
        AssertSilent("context.RegisterSourceOutput(Feed.One<Plain>(), (output, item) => output.AddSource(\"A.g.cs\", item.Name));");

    [Theory]
    [InlineData("\"internal sealed class MarkAttribute : System.Attribute { }\"")]
    [InlineData("Microsoft.CodeAnalysis.Text.SourceText.From(\"namespace A { sealed class MarkAttribute : System.Attribute { } }\", System.Text.Encoding.UTF8)")]
    public void Findings_ForAMarkerAttributeThatIsNotEmbedded_NameIt(string text) => AssertFound(
        PostInitialized(text),
        "adds MarkAttribute without [Embedded], so it exists twice where one project sees the internals of another",
        "call AddEmbeddedAttributeDefinition() and put [global::Microsoft.CodeAnalysis.EmbeddedAttribute] above the class");

    [Theory]
    [InlineData("\"[global::Microsoft.CodeAnalysis.EmbeddedAttribute] internal sealed class MarkAttribute : System.Attribute { }\"")]
    [InlineData("\"public sealed class MarkAttribute : System.Attribute { }\"")]
    [InlineData("\"internal sealed class Tools { }\"")]
    public void Findings_ForPostInitializationTextThatIsFine_AreEmpty(string text) => AssertSilent(PostInitialized(text));

    [Theory]
    [InlineData("static string Text() => \"// \" + DateTime.Now.Year;", "DateTime.Now")]
    [InlineData("static string Text() => \"// \" + Guid.NewGuid();", "Guid.NewGuid")]
    [InlineData("static int Next() => new Random().Next();", "new Random()")]
    [InlineData("static int Next() => Random.Shared.Next();", "Random.Shared")]
    public void Findings_ForAValueThatChangesOnEveryRun_NameIt(string member, string value) => AssertFound(
        "",
        value + " gives the generated text a new value on every run",
        "leave it out: the same input must give the same text",
        member);

    [Fact]
    public void Findings_ForNormalizeWhitespace_OfferAStringBuilder() => AssertFound(
        "",
        "NormalizeWhitespace copies the whole generated tree on every run",
        "write the text with its indentation in a StringBuilder",
        "static string Text(ClassDeclarationSyntax node) => node.NormalizeWhitespace().ToString();");

    [Theory]
    [InlineData("static void Check(string name) { if (name.Length == 0) throw new InvalidOperationException(name); }", "InvalidOperationException")]
    [InlineData("static string Check(string? name) => name ?? throw new ArgumentException(name);", "ArgumentException")]
    public void Findings_ForAThrowInAGenerator_OfferADiagnostic(string member, string type) => AssertFound(
        "",
        "throws " + type + ", and the compiler then drops everything this generator makes",
        "report a diagnostic with ReportDiagnostic and return",
        member);

    [Theory]
    [InlineData("static int Next() => new Random(1).Next();")]
    [InlineData("static int Pick(int value) => value switch { 1 => 2, _ => throw new InvalidOperationException() };")]
    [InlineData("static void Check(string name) => throw new OperationCanceledException(name);")]
    [InlineData("static void Check(string name) { try { throw new InvalidOperationException(name); } catch (InvalidOperationException) { } }")]
    public void Findings_ForAGeneratorBodyThatIsFine_AreEmpty(string member) => AssertSilent("", member);

    [Theory]
    [InlineData("static class Execute { static string Text(ClassDeclarationSyntax node) => node.NormalizeWhitespace().ToString(); }", "NormalizeWhitespace copies the whole generated tree on every run")]
    [InlineData("static int count;", "the generator keeps count from one run to the next")]
    public void Findings_InAnotherPartOfAGenerator_AreFound(string member, string measured)
    {
        var first = Source("", "").Replace("sealed class Sample", "sealed partial class SampleGenerator", StringComparison.Ordinal);

        Assert.Equal(measured, Assert.Single(FoundIn(first + "\npartial class SampleGenerator { " + member + " }")).Measured);
    }

    [Fact]
    public void Findings_ForAClassThatIsOnlyNamedGenerator_AreEmpty() =>
        Assert.Empty(FoundIn("using System; sealed class ReportGenerator { int count; int Next() => count++; DateTime Now() => DateTime.Now; }"));

    [Fact]
    public void Findings_OutsideAGenerator_AreEmpty() => Assert.Empty(FoundIn(
        "using System; sealed class Sample { DateTime Now() => DateTime.Now; Guid Next() => Guid.NewGuid(); int count; int Count() => count++; void Fail() => throw new InvalidOperationException(); }"));

    private const string Helpers = """
        static bool IsMarked(SyntaxNode node, CancellationToken token) => node is TypeDeclarationSyntax type && type.AttributeLists.Any();
        static int Depth(GeneratorSyntaxContext found, CancellationToken token)
        {
            var depth = 0;
            var type = found.SemanticModel.GetDeclaredSymbol(found.Node, token) as INamedTypeSymbol;
            while (type is not null) { depth++; type = type.BaseType; }
            return depth;
        }
        """;

    private static string Output(string type) => "context.RegisterSourceOutput(Feed.Items<" + type + ">(), (output, item) => { });";

    private static string Search(string predicate, string transform) => "var found = context.SyntaxProvider.CreateSyntaxProvider(" + predicate + ", " + transform + ");";

    private static string PostInitialized(string text) => "context.RegisterPostInitializationOutput(output => output.AddSource(\"Mark.g.cs\", " + text + "));";

    private static string Named(string hint) =>
        "static void Name(SourceProductionContext output, INamedTypeSymbol type, ClassDeclarationSyntax node, Plain item) => output.AddSource(" + hint + ", item.Name);";

    private static void AssertFound(string body, string measured, string fix, string members = "")
    {
        var finding = Assert.Single(FoundIn(Source(body, members)));

        Assert.Equal(measured, finding.Measured);
        Assert.Equal(fix, finding.Fix);
    }

    private static void AssertSilent(string body, string members = "") => Assert.Empty(FoundIn(Source(body, members)));

    private static IReadOnlyList<PolicyFinding> FoundIn(string source)
    {
        Assert.Empty(Probe.Errors(source));

        return Probe.Findings(source);
    }

    private static string Source(string body, string members) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Collections.Immutable;
        using System.Linq;
        using System.Threading;
        using Microsoft.CodeAnalysis;
        using Microsoft.CodeAnalysis.CSharp;
        using Microsoft.CodeAnalysis.CSharp.Syntax;
        using Microsoft.CodeAnalysis.Diagnostics;
        using Stub;
        [Generator] public sealed class Sample : IIncrementalGenerator
        {
            public void Initialize(IncrementalGeneratorInitializationContext context) { {{body}} }
            {{members}}
        }
        """;
}
