using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class XamlLostKeysTests
{
    private const string Diff = """
        diff --git a/src/Dark.xaml b/src/Dark.xaml
        deleted file mode 100644
        --- a/src/Dark.xaml
        +++ /dev/null
        @@ -1,1 +0,0 @@
        -<ResourceDictionary />
        diff --git a/src/Light.xaml b/src/Light.xaml
        --- a/src/Light.xaml
        +++ b/src/Light.xaml
        @@ -3,1 +2,0 @@
        -    <SolidColorBrush x:Key="PanelBrush" />
        """;

    private const string Light = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <SolidColorBrush x:Key="PanelBrush" />
        </ResourceDictionary>
        """;

    private static readonly string Root = Path.Combine(Path.GetTempPath(), "terse-lost-keys");

    [Theory]
    [InlineData(null)]
    [InlineData("<ResourceDictionary")]
    public async Task DeclaredAsync_WhenOneFilesTextAtTheRefCannotBeReadOrParsed_NamesOnlyTheKeysOfTheOther(string? dark)
    {
        var touched = TouchedLines.From(Diff, [], Root, (path, _) => Task.FromResult(path is "src/Dark.xaml" ? dark : Light));

        var declared = await XamlLostKeys.DeclaredAsync(Root, touched, TestContext.Current.CancellationToken);

        Assert.Equal(["PanelBrush"], declared);
    }

    [Fact]
    public async Task DeclaredAsync_WithNoWayToReadTheRef_NamesNoKey() =>
        Assert.Empty(await XamlLostKeys.DeclaredAsync(Root, TouchedLines.From(Diff, [], Root), TestContext.Current.CancellationToken));
}
