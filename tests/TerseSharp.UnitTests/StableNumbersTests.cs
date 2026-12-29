using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class StableNumbersTests
{
    [Theory]
    [InlineData("public class Order { [ProtoMember(7)] public int Size { get; set; } }", "public class Order { [ProtoMember(8)] public int Size { get; set; } }", "changes the number of Size from 7 to 8")]
    [InlineData("public class Order { [ProtoBuf.ProtoMemberAttribute(7, Name = \"s\")] public int size; }", "public class Order { [ProtoMember(8)] public int size; }", "changes the number of size from 7 to 8")]
    [InlineData("public class Order { [DataMember(Name = \"s\", Order = 1)] public int Size { get; set; } }", "public class Order { [DataMember(Name = \"s\", Order = 2)] public int Size { get; set; } }", "changes the number of Size from 1 to 2")]
    [InlineData("public class Order { [ProtoMember(3)] public decimal Price { get; set; } }", "public class Order { [ProtoMember(3)] public long Volume { get; set; } }", "gives Volume the number 3, which was decimal Price")]
    [InlineData("public enum Side { None, Buy, Sell }", "public enum Side { None, Hold, Buy, Sell }", "changes the value of Buy from 1 to 2 and 1 more behind it")]
    [InlineData("public enum Side { None, Buy, Sell }", "public enum Side { None, Sell }", "changes the value of Sell from 2 to 1")]
    [InlineData("public enum Side { None = Start, Buy }", "public enum Side { None = Start, Hold, Buy }", "changes the value of Buy from Start+1 to Start+2")]
    [InlineData("public enum Side { Low = -1, High = 0x10 }", "public enum Side { Low = -1, High }", "changes the value of High from 16 to 0")]
    [InlineData("public record Order([property: ProtoMember(1)] int Size);", "public record Order([property: ProtoMember(2)] int Size);", "changes the number of Size from 1 to 2")]
    [InlineData("partial class Order { [ProtoMember(1)] public int Size { get; set; } } partial class Order { [ProtoMember(2)] public int Price { get; set; } }", "partial class Order { [ProtoMember(1)] public int Size { get; set; } } partial class Order { [ProtoMember(3)] public int Price { get; set; } }", "changes the number of Price from 2 to 3")]
    public void Findings_ForANumberInUseThatMoves_NameTheOldAndTheNewNumber(string before, string after, string measured) =>
        Assert.Equal([measured], Measured(before, after));

    [Theory]
    [InlineData("public class Order { [ProtoMember(1)] public int Size { get; set; } }", "public class Order { [ProtoMember(1)] public int Size { get; set; } [ProtoMember(2)] public int Price { get; set; } }")]
    [InlineData("public class Order { [ProtoMember(1)] public int Size { get; set; } }", "public class Order { [ProtoMember(1)] public int Volume { get; set; } }")]
    [InlineData("public class Order { [ProtoMember(1)] public int Size { get; set; } }", "public class Order { }")]
    [InlineData("public class Order { [Key] public int Size { get; set; } [Range(1, 2)] public int Price { get; set; } }", "public class Order { [Range(3, 4)] public int Price { get; set; } }")]
    [InlineData("public enum Side { None, Buy }", "public enum Side { None, Buy, Sell }")]
    [InlineData("public enum Side { None, Buy }", "public enum Side { None = 0, Purchase = 1 }")]
    [InlineData("enum Side { None, Buy }", "enum Side { None, Hold, Buy }")]
    [InlineData("public enum Side { None, Buy, Default = Buy }", "public enum Side { None, Purchase, Default = Purchase }")]
    [InlineData("public enum Side { Low = 1 << 2 }", "public enum Side { Low = 4 }")]
    [InlineData("public enum Side { All = Read | Write }", "public enum Side { All = Write | Read }")]
    [InlineData("namespace One; public enum Side { None, Buy }", "namespace Two; public enum Side { Buy, None }")]
    public void Findings_ForAnAppendedRenamedOrRemovedMember_AreNone(string before, string after) =>
        Assert.Empty(Measured(before, after));

    [Fact]
    public void Findings_ForAnAttributeTheProjectNames_FollowItToo()
    {
        const string Before = "public class Order { [Slot(1)] public int Size { get; set; } }";
        const string After = "public class Order { [Slot(2)] public int Size { get; set; } }";

        Assert.Empty(Measured(Before, After));
        Assert.Equal(["changes the number of Size from 1 to 2"], Measured(Before, After, """{"policy":{"rules":{"stableNumbers":{"attributes":["Slot"]}}}}"""));
    }

    [Theory]
    [InlineData("SlotAttribute", "")]
    [InlineData("[Slot]", "stableNumbers.attributes")]
    public void Parse_ForAnAttributeName_ReadsTheLongFormAndNamesWhatItCannotRead(string attribute, string ignored)
    {
        var policy = "{\"policy\":{\"rules\":{\"stableNumbers\":{\"attributes\":[\"" + attribute + "\"]}}}}";

        Assert.Equal(ignored, string.Join(',', PolicySettings.Parse(policy).Ignored));
        Assert.Equal(ignored.Length is 0 ? 1 : 0, Measured("public class Order { [Slot(1)] public int Size { get; set; } }", "public class Order { [Slot(2)] public int Size { get; set; } }", policy).Length);
    }

    [Theory]
    [InlineData("public enum Side { Low = 1 << 2 }", "public enum Side { Low = 1 << 3 }", "changes the value of Low from 4 to 8")]
    [InlineData("public enum Side { None, Buy, Default = Buy }", "public enum Side { None, Hold, Buy, Default = Buy }", "changes the value of Buy from 1 to 2 and 1 more behind it")]
    [InlineData("public enum Side { None, Buy, Default = Buy }", "public enum Side { None, Purchase, Default = Purchase }", "")]
    [InlineData("public enum Side : ulong { Top = 0xFFFFFFFFFFFFFFFF }", "public enum Side : ulong { Top = 18446744073709551615 }", "")]
    public async Task FindingsAsync_ForAComputedValue_CompareWhatItComesTo(string before, string after, string measured)
    {
        using var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Shop", LanguageNames.CSharp).AddMetadataReference(MetadataReference.CreateFromFile(typeof(object).Assembly.Location));
        var document = project.AddDocument("Side.cs", before, filePath: Path.GetFullPath("Side.cs"));
        var held = new PolicyTarget(document.Project.Solution, [document.Id], Path.GetFullPath("."));
        var changed = held with { Solution = document.WithText(Microsoft.CodeAnalysis.Text.SourceText.From(after)).Project.Solution };

        var findings = await StableNumbers.FindingsAsync(held, changed, PolicySettings.Parse("""{"policy":{}}"""), TestContext.Current.CancellationToken);

        Assert.Equal(measured, string.Join(',', findings.Select(static finding => finding.Measured)));
    }

    [Fact]
    public void Findings_WhereTheRuleIsOff_AreNone() =>
        Assert.Empty(Measured("public enum Side { None, Buy }", "public enum Side { Buy, None }", """{"policy":{"rules":{"stableNumbers":false}}}"""));

    private static string[] Measured(string before, string after, string policy = """{"policy":{}}""") =>
        [.. StableNumbers.Findings(Root(before), Root(after), "src/Order.cs", PolicySettings.Parse(policy)).Select(static finding => finding.Measured)];

    private static SyntaxNode Root(string source) =>
        CSharpSyntaxTree.ParseText(source, cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken);
}
