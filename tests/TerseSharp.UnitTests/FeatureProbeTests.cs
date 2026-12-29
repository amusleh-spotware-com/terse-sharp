using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class FeatureProbeTests
{
    [Fact]
    public void Compiles_ForThisFrameworkAtItsNewestLanguage_AcceptsEveryFeature() =>
        Assert.All(Enum.GetValues<LanguageFeature>(), static feature => Assert.True(FeatureProbe.Compiles(Compilation(LanguageVersion.Preview, "newest"), feature), feature.ToString()));

    [Theory]
    [InlineData(LanguageFeature.ReadOnlyStruct, true)]
    [InlineData(LanguageFeature.PropertyPattern, false)]
    [InlineData(LanguageFeature.Record, false)]
    [InlineData(LanguageFeature.ListPattern, false)]
    [InlineData(LanguageFeature.CollectionExpression, false)]
    [InlineData(LanguageFeature.ClosedType, false)]
    internal void Compiles_AtCSharpSevenThree_AcceptsOnlyWhatThatVersionHas(LanguageFeature feature, bool expected) =>
        Assert.Equal(expected, FeatureProbe.Compiles(Compilation(LanguageVersion.CSharp7_3, "old"), feature));

    [Theory]
    [InlineData(LanguageFeature.PropertyPattern, true)]
    [InlineData(LanguageFeature.InitAccessor, false)]
    [InlineData(LanguageFeature.RequiredMember, false)]
    [InlineData(LanguageFeature.LockType, false)]
    [InlineData(LanguageFeature.ClosedType, false)]
    internal void Compiles_WhereTheFrameworkLacksATheCompilerNeeds_RefusesTheFeatureWhateverTheLanguage(LanguageFeature feature, bool expected) =>
        Assert.Equal(expected, FeatureProbe.Compiles(Bare(), feature));

    [Fact]
    public void Compiles_AfterTheProjectDeclaresWhatTheFrameworkLacks_AnswersAgain()
    {
        var tree = CSharpSyntaxTree.ParseText(
            "namespace System.Runtime.CompilerServices { public static class IsExternalInit { } }",
            new CSharpParseOptions(LanguageVersion.Preview),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(FeatureProbe.Compiles(Bare(), LanguageFeature.InitAccessor));
        Assert.True(FeatureProbe.Compiles(Bare().AddSyntaxTrees(tree), LanguageFeature.InitAccessor));
    }

    private static CSharpCompilation Compilation(LanguageVersion version, string name) => CSharpCompilation.Create(
        name,
        [CSharpSyntaxTree.ParseText("class Own { }", new CSharpParseOptions(version))],
        new CodeRuleProbe(TerseSharp.Core.PolicyRule.StringEquality).References);

    private static CSharpCompilation Bare() => CSharpCompilation.Create(
        "bare",
        [
            CSharpSyntaxTree.ParseText(
                "namespace System { public class Object { } public abstract class ValueType { } public struct Void { } public struct Int32 { } public struct Boolean { } public class String { public int Length => 0; } public class Attribute { } public abstract class Enum { } }",
                new CSharpParseOptions(LanguageVersion.Preview)),
        ]);
}
