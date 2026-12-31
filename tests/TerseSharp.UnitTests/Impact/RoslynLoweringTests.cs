using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core.Impact;

namespace TerseSharp.UnitTests.Impact;

public sealed class RoslynLoweringTests
{
    private const string Usings = "using System; using System.Collections.Generic; using System.Threading.Tasks;\n";
    private const string Held = "public async Task<int> Held(int[] numbers) { Span<int> all = numbers; await Task.Yield(); return all.Length; }";
    private const string Other = "public class Other { " + Held + " }";

    [Theory]
    [InlineData("public class Judged { " + Held + " public int Fine() => 1; }", 1)]
    [InlineData("public class Outer { public class Judged { " + Held + " } }", 1)]
    [InlineData("public struct Judged { " + Held + " }", 1)]
    [InlineData("public class Judged<T> { public IEnumerable<T> Yielded(T[] items) { Span<T> all = items; yield return all[0]; yield return all[1]; } }", 1)]
    [InlineData("public partial class Judged { private readonly Func<int[], Task<int>> go = async numbers => { Span<int> all = numbers; await Task.Yield(); return all.Length; }; }\npublic partial class Judged { public Judged() { } }", 1)]
    [InlineData("public static class Judged { extension(int[] numbers) { public async Task<int> Held() { Span<int> all = numbers; await Task.Yield(); return all.Length; } } }", 1)]
    [InlineData("public class Judged { public async Task<int> Fine(int[] numbers) { await Task.Yield(); return numbers.Length; } }", 0)]
    public void Diagnose_ForOneType_FindsWhatAnEmitOfTheProjectFindsInIt(string judged, int expected)
    {
        var compilation = Compiled(judged + "\n" + Other);
        var type = compilation.SyntaxTrees.Single().GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<TypeDeclarationSyntax>().First(static declared => declared.Identifier.ValueText is "Judged");
        var symbol = compilation.GetSemanticModel(type.SyntaxTree).GetDeclaredSymbol(type, TestContext.Current.CancellationToken)!;
        var found = RoslynLowering.Diagnose(compilation, new([symbol]), TestContext.Current.CancellationToken);
        var emitted = Compiled(judged).Emit(Stream.Null, cancellationToken: TestContext.Current.CancellationToken).Diagnostics;

        Assert.NotNull(found);
        Assert.Equal(expected, Errors(found.Value).Length);
        Assert.Equal(Errors(emitted), Errors(found.Value));
    }

    private static string[] Errors(IEnumerable<Diagnostic> found) =>
        [.. found.Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error).Select(static diagnostic => diagnostic.ToString())];

    private static CSharpCompilation Compiled(string source) => CSharpCompilation.Create(
        "Lowered",
        [CSharpSyntaxTree.ParseText(Usings + source, cancellationToken: TestContext.Current.CancellationToken)],
        [.. new[] { "System.Private.CoreLib", "System.Runtime" }.Select(static name => MetadataReference.CreateFromFile(System.Reflection.Assembly.Load(name).Location))],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
}
