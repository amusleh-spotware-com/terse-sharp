using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.UnitTests.Impact.Net;

internal sealed class NetGenerator(string source) : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context) =>
        context.RegisterSourceOutput(context.ParseOptionsProvider, (output, _) => output.AddSource("Made.g.cs", SourceText.From(source, Encoding.UTF8)));
}
