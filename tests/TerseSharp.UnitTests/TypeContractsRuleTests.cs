using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class TypeContractsRuleTests
{
    private const string Shared = "using System; using System.ComponentModel; [AttributeUsage(AttributeTargets.All)] public sealed class KeepNameAttribute : Attribute { } public interface IConverter { } public abstract class Notifying : INotifyPropertyChanged { public event PropertyChangedEventHandler? PropertyChanged; } ";

    [Theory]
    [InlineData("enum => [KeepName]", "public enum Side { Buy }", "Side does not carry [KeepName]", "put [KeepName] on Side")]
    [InlineData("enumMember => [KeepName]", "public enum Side { [KeepName] Buy, Sell }", "Sell does not carry [KeepName]", "put [KeepName] on Sell")]
    [InlineData("class : IConverter => [KeepName]", "public sealed class PriceConverter : IConverter { }", "PriceConverter does not carry [KeepName]", "put [KeepName] on PriceConverter")]
    [InlineData("class *ViewModel => System.ComponentModel.INotifyPropertyChanged", "public sealed class OrderViewModel { }", "OrderViewModel is no System.ComponentModel.INotifyPropertyChanged", "make OrderViewModel a System.ComponentModel.INotifyPropertyChanged, or give it a name the contract does not cover")]
    public void Findings_ForATypeThatBreaksItsContract_NameTheTypeAndTheDemand(string contract, string type, string measured, string fix)
    {
        var probe = Requiring(contract);
        var finding = Assert.Single(probe.Findings(Shared + type));

        Assert.Empty(probe.Errors(Shared + type));
        Assert.Equal((measured, fix), (finding.Measured, finding.Fix));
    }

    [Theory]
    [InlineData("enum => [KeepName]", "[KeepName] public enum Side { Buy } public sealed class Holder { private enum Hidden { One } }")]
    [InlineData("enumMember => [KeepName]", "public sealed class Holder { private enum Hidden { One } }")]
    [InlineData("class : IConverter => [KeepName]", "[KeepName] public abstract class Based : IConverter { } public sealed class Leaf : Based { } public sealed class Plain { }")]
    [InlineData("class *ViewModel => INotifyPropertyChanged", "public sealed class OrderViewModel : Notifying { } public static class ToViewModel { } public interface IViewModel { }")]
    [InlineData("interface *Converter => IConverter", "public interface IPriceConverter : IConverter { }")]
    [InlineData("class *Notifying => Notifying", "public sealed class OrderNotifying : Notifying { }")]
    public void Findings_ForATypeThatKeepsItsContractOrHasNone_AreNone(string contract, string type)
    {
        var probe = Requiring(contract);

        Assert.Empty(probe.Errors(Shared + type));
        Assert.Empty(probe.Measured(Shared + type));
    }

    [Theory]
    [InlineData("class *ViewModel => INotifyPropertyChanged", "public sealed class OrderViewModel : MissingBase { }")]
    [InlineData("class *ViewModel => [KeepName]", "public sealed class OrderViewModel : MissingBase { }")]
    [InlineData("class *ViewModel => INotifyPropertyChanged", "public sealed class OrderViewModel : IMissing { }")]
    public void Findings_ForATypeWithABaseThatDoesNotResolve_ClaimNothing(string contract, string type)
    {
        var probe = Requiring(contract);

        Assert.NotEmpty(probe.Errors(Shared + type));
        Assert.Empty(probe.Measured(Shared + type));
    }

    [Theory]
    [InlineData("src/Wire/Side.cs", 1)]
    [InlineData("src/Shop/Side.cs", 0)]
    public void Findings_ForAContractWithAPath_FollowIt(string path, int count) =>
        Assert.Equal(count, (Requiring("enum => [KeepName] in src/Wire/, src/Ipc/") with { Path = path }).Measured(Shared + "public enum Side { Buy }").Length);

    [Theory]
    [InlineData("src/Wire/Side.cs", 1)]
    [InlineData("tests/Side.cs", 0)]
    public void Findings_ForARuleLimitedToAFolder_FollowIt(string path, int count)
    {
        var probe = new CodeRuleProbe(PolicyRule.TypeContracts) { Path = path, Policy = """{"policy":{"rules":{"typeContracts":{"require":["enum => [KeepName]"],"paths":["src/"]}}}}""" };

        Assert.Equal(count, probe.Measured(Shared + "public enum Side { Buy }").Length);
    }

    [Theory]
    [InlineData("enum => [KeepName] in src/, ")]
    [InlineData("enum => [KeepName] at src/")]
    [InlineData("enum [KeepName]")]
    [InlineData("gadget => [KeepName]")]
    [InlineData("class : => [KeepName]")]
    [InlineData("class one two => [KeepName]")]
    [InlineData("class =>")]
    [InlineData("class => [One],[Two]")]
    [InlineData("enumMember : Side => [KeepName]")]
    [InlineData("enumMember => IConverter")]
    [InlineData("enum => IConverter")]
    public void Parse_ForAContractItCannotRead_IsNullAndThePolicyNamesTheSetting(string contract)
    {
        Assert.Null(TypeContractText.Parse(contract));
        Assert.Equal(["typeContracts.require"], PolicySettings.Parse(PolicyOf(contract)).Ignored);
    }

    private static CodeRuleProbe Requiring(string contract) => new(PolicyRule.TypeContracts) { Policy = PolicyOf(contract) };

    private static string PolicyOf(string contract) => "{\"policy\":{\"rules\":{\"typeContracts\":{\"require\":[\"" + contract + "\"]}}}}";
}
