using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class AttributeLiteralsTests
{
    private const string ProbeSource = "namespace Probe; public sealed class Inert : System.Attribute { } public class DerivedFromReserved : System.ComponentModel.DataAnnotations.ValidationAttribute { }";

    [Theory]
    [InlineData("class C { [D(\"a\")] void M() { } }", "class C { [D(\"b\")] void M() { } }", true)]
    [InlineData("class C { [D(Name = \"a\")] int P => 1; }", "class C { [D(Name = \"b\")] int P => 1; }", true)]
    [InlineData("class C { [D(\"a\")] void M() { } }", "class C { [D(\"a\", \"b\")] void M() { } }", false)]
    [InlineData("class C { [D(\"a\")] void M() { } }", "class C { [E(\"a\")] void M() { } }", false)]
    [InlineData("class C { [D(\"a\")] void M() { } }", "class C { [D($\"a\")] void M() { } }", false)]
    [InlineData("class C { void M([D(\"a\")] int p) { } }", "class C { void M([D(\"b\")] int p) { } }", false)]
    [InlineData("[assembly: D(\"a\")] class C { }", "[assembly: D(\"b\")] class C { }", false)]
    [InlineData("class C { [D(1)] void M() { } }", "class C { [D(2)] void M() { } }", false)]
    [InlineData("class C { [D(\"a\")] void M() { } }", "class C { [D(\"a\")] int M() => 0; }", false)]
    public void Masked_ComparingTwoVersions_IsBodyOnlyExactlyWhenOnlyAMemberAttributeStringLiteralMoved(string before, string after, bool expected) =>
        Assert.Equal(expected, EditGate.BodyOnly(AttributeLiterals.Masked(Root(before)), AttributeLiterals.Masked(Root(after))));

    [Fact]
    public void Changed_NamesOnlyTheAttributeWhoseLiteralMoved() =>
        Assert.Equal("E(\"y\")", Assert.Single(AttributeLiterals.Changed(Root("class C { [D(\"a\")] [E(\"x\")] void M() { } }"), Root("class C { [D(\"a\")] [E(\"y\")] void M() { } }"))).ToString());

    [Theory]
    [InlineData("System.ComponentModel.DescriptionAttribute", true)]
    [InlineData("Probe.Inert", true)]
    [InlineData("System.ObsoleteAttribute", false)]
    [InlineData("System.Diagnostics.ConditionalAttribute", false)]
    [InlineData("System.Diagnostics.CodeAnalysis.ExperimentalAttribute", false)]
    [InlineData("System.Runtime.CompilerServices.CompilerFeatureRequiredAttribute", false)]
    [InlineData("System.ComponentModel.DataAnnotations.RegularExpressionAttribute", false)]
    [InlineData("Probe.DerivedFromReserved", false)]
    [InlineData("Probe.Missing", false)]
    public void Inert_ForAnAttributeClass_IsTrueOnlyOutsideTheNamespacesTheCompilerInterprets(string metadataName, bool expected) =>
        Assert.Equal(expected, AttributeLiterals.Inert(Compilation().GetTypeByMetadataName(metadataName)));

    private static SyntaxNode Root(string text) =>
        CSharpSyntaxTree.ParseText(text, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);

    private static CSharpCompilation Compilation() =>
        CSharpCompilation.Create(
            "Probe",
            [CSharpSyntaxTree.ParseText(ProbeSource, cancellationToken: TestContext.Current.CancellationToken)],
            [.. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(static path => MetadataReference.CreateFromFile(path))]);
}
