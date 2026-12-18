using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class ByRefHazardTests
{
    [Fact]
    public void Carries_ForAnAwaitMemberHoldingOnlyPlainValues_IsFalseSoTheEmitIsSkipped() =>
        Assert.False(Carries("var total = 1; await Task.Yield(); return total + numbers.Length;"));

    [Theory]
    [InlineData("ReadOnlySpan<byte> bytes = stackalloc byte[1]; await Task.Yield(); return bytes.Length;")]
    [InlineData("ref int first = ref numbers[0]; await Task.Yield(); return first;")]
    [InlineData("First() += await Task.FromResult(1); return 0;")]
    [InlineData("lock (gate) { } await Task.Yield(); return 0;")]
    [InlineData("foreach (var item in bag) { await Task.Yield(); } return 0;")]
    [InlineData("static T Echo<T>(T value) where T : allows ref struct => value; await Task.Yield(); return 0;")]
    public void Carries_ForAMemberWithAByRefValueTheEmitCanReject_IsTrue(string body) =>
        Assert.True(Carries(body));

    private static bool Carries(string body)
    {
        var tree = CSharpSyntaxTree.ParseText("using System; using System.Threading.Tasks; static class C { static readonly object gate = new(); static int[] numbers = new int[1]; static ref int First() => ref numbers[0]; static Bag bag; ref struct Walker { public int Current => 0; public bool MoveNext() => false; } struct Bag { public Walker GetEnumerator() => default; } static async Task<int> M() { " + body + " } }", cancellationToken: TestContext.Current.CancellationToken);
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create("probe", [tree], references);
        var member = tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.Text == "M");

        return ByRefHazard.Carries(member, compilation.GetSemanticModel(tree));
    }
}
