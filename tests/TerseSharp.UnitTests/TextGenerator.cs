using Microsoft.CodeAnalysis;

namespace TerseSharp.UnitTests;

internal sealed class TextGenerator(string text) : IIncrementalGenerator
{
    public void Initialize(IncrementalGeneratorInitializationContext context) =>
        context.RegisterPostInitializationOutput(output => output.AddSource("Made.g.cs", text));
}
