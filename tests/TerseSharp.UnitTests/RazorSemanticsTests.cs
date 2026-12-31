using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class RazorSemanticsTests
{
    private const string Library = """
        using System;
        public class Rootless<T1, T2, T3> { }
        namespace Microsoft.AspNetCore.Components
        {
            public sealed class ParameterAttribute : Attribute { }
            public delegate void RenderFragment(object builder);
            public delegate RenderFragment RenderFragment<TValue>(TValue value);
        }
        namespace Fixture
        {
            using Microsoft.AspNetCore.Components;
            public class Listed { [Parameter] public RenderFragment<int> Row { get; set; } }
            public sealed class Derived : Listed { }
            public sealed class Framed { [Parameter] public RenderFragment ChildContent { get; set; } }
            public sealed class Unmarked { public RenderFragment<int> Row { get; set; } }
        }
        namespace Fixture.Grids
        {
            public class Single<T1> { }
            public class Triple<T1, T2, T3> { }
            public class Mixed<T1, T2, T3, T4, T5> { }
            public class Mixed<T1, T2, T3> { }
            public class Both<T1, T2, T3> { }
            public class Both { }
        }
        """;

    [Theory]
    [InlineData("Listed", "Context", true)]
    [InlineData("Derived", "Context", true)]
    [InlineData("Listed", "context", false)]
    [InlineData("Listed", "Other", false)]
    [InlineData("Framed", "Context", false)]
    [InlineData("Unmarked", "Context", false)]
    public void Accepts_Context_OnlyWhereAParameterIsATemplateWithAValue(string component, string attribute, bool expected) =>
        Assert.Equal(expected, RazorSemantics.Describe(Resolved(component) ?? throw new InvalidOperationException(component)).Accepts(attribute));

    [Theory]
    [InlineData("Single", "Fixture.Grids.Single<T1>")]
    [InlineData("Triple", "Fixture.Grids.Triple<T1, T2, T3>")]
    [InlineData("Fixture.Grids.Triple", "Fixture.Grids.Triple<T1, T2, T3>")]
    [InlineData("Mixed", "Fixture.Grids.Mixed<T1, T2, T3>")]
    [InlineData("Both", "Fixture.Grids.Both")]
    [InlineData("Rootless", "Rootless<T1, T2, T3>")]
    [InlineData("Absent", null)]
    [InlineData("Fixture.Nowhere.Triple", null)]
    public void Resolve_ForAGenericComponent_FindsTheOneWithTheFewestTypeParameters(string tag, string? expected) =>
        Assert.Equal(expected, Resolved(tag)?.ToDisplayString());

    private static INamedTypeSymbol? Resolved(string tag)
    {
        var compilation = CSharpCompilation.Create(
            "semantics",
            [CSharpSyntaxTree.ParseText(Library, cancellationToken: TestContext.Current.CancellationToken)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static diagnostic => diagnostic.Severity is DiagnosticSeverity.Error));

        return RazorSemantics.Resolve(compilation, ["Fixture", "Fixture.Grids"], tag);
    }
}
