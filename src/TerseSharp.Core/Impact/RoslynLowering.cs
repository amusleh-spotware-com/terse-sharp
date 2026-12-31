using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Emit;

namespace TerseSharp.Core.Impact;

internal static class RoslynLowering
{
    private const string Roslyn = ", Microsoft.CodeAnalysis";
    private const string Bag = "Microsoft.CodeAnalysis.DiagnosticBag" + Roslyn;
    private const string Builder = "Microsoft.CodeAnalysis.Emit.CommonPEModuleBuilder" + Roslyn;
    private const string TestData = "Microsoft.CodeAnalysis.CodeGen.CompilationTestData" + Roslyn;
    private const string Symbol = "Microsoft.CodeAnalysis.Symbols.ISymbolInternal" + Roslyn;
    private const string Filter = "System.Predicate`1[[" + Symbol + "]]";

    private static readonly Type? Wanted = typeof(Compilation).Assembly.GetType("Microsoft.CodeAnalysis.Symbols.ISymbolInternal") is { } symbol ? typeof(Predicate<>).MakeGenericType(symbol) : null;

    public static ImmutableArray<Diagnostic>? Diagnose(Compilation compilation, LoweredTypes types, CancellationToken cancellationToken)
    {
        if (Wanted is null)
            return null;

        try
        {
            return Lowered(compilation, Delegate.CreateDelegate(Wanted, types, ((Predicate<object>)types.Holds).Method), cancellationToken);
        }
        catch (Exception failure) when (failure is MissingMemberException or TypeLoadException or ArgumentException or BadImageFormatException)
        {
            return null;
        }
    }

    public static ISymbol Exposed(object symbol) => GetISymbol(symbol);

    private static ImmutableArray<Diagnostic> Lowered(Compilation compilation, object filter, CancellationToken cancellationToken)
    {
        var bag = CreateBag();

        if (CreateBuilder(compilation, bag, null, new EmitOptions(), null, null, null, null, cancellationToken) is { } builder)
            CompileMethods(compilation, builder, emittingPdb: false, bag, filter, cancellationToken);

        return ToReadOnly(bag, forceResolution: false);
    }

    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    [return: UnsafeAccessorType(Bag)]
    private static extern object CreateBag();

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "ToReadOnly")]
    private static extern ImmutableArray<Diagnostic> ToReadOnly([UnsafeAccessorType(Bag)] object bag, bool forceResolution);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "GetISymbol")]
    private static extern ISymbol GetISymbol([UnsafeAccessorType(Symbol)] object symbol);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CheckOptionsAndCreateModuleBuilder")]
    [return: UnsafeAccessorType(Builder)]
    private static extern object? CreateBuilder(
        Compilation compilation,
        [UnsafeAccessorType(Bag)] object diagnostics,
        IEnumerable<ResourceDescription>? manifestResources,
        EmitOptions options,
        IMethodSymbol? debugEntryPoint,
        Stream? sourceLinkStream,
        IEnumerable<EmbeddedText>? embeddedTexts,
        [UnsafeAccessorType(TestData)] object? testData,
        CancellationToken cancellationToken);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "CompileMethods")]
    private static extern bool CompileMethods(
        Compilation compilation,
        [UnsafeAccessorType(Builder)] object moduleBuilder,
        bool emittingPdb,
        [UnsafeAccessorType(Bag)] object diagnostics,
        [UnsafeAccessorType(Filter)] object? filterOpt,
        CancellationToken cancellationToken);
}
