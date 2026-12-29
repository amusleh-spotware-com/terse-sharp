using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class PipelineValue
{
    private const int Deepest = 4;

    public static IEnumerable<PipelineFault> Faults(ITypeSymbol value, bool isCombined) => value switch
    {
        INamedTypeSymbol { IsTupleType: true } tuple => tuple.TupleElements.SelectMany(static element => Faults(element.Type, isCombined: true)),
        INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments: [var inner] } => Faults(inner, isCombined),
        INamedTypeSymbol { TypeArguments: [var item] } when RuleGuards.IsNamed(value, "System.Collections.Immutable.ImmutableArray`1") => Faults(item, isCombined: true),
        _ when isCombined && GeneratorApi.IsCompilation(value) => [],
        _ => Held(value, value.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), 0),
    };

    private static IEnumerable<PipelineFault> Held(ITypeSymbol type, string shown, int depth)
    {
        if (PipelineKind.Find(type) is { } kind)
            return [new(shown, kind)];

        return depth < Deepest && ComparesItsFields(type) ? Stored(type, depth + 1) : [];
    }

    private static IEnumerable<PipelineFault> Stored(ITypeSymbol type, int depth) => type
        .GetMembers()
        .OfType<IFieldSymbol>()
        .Where(static field => !field.IsStatic)
        .SelectMany(field => Held(field.Type, type.Name + "." + (field.AssociatedSymbol?.Name ?? field.Name), depth));

    private static bool ComparesItsFields(ITypeSymbol type) =>
        !type.DeclaringSyntaxReferences.IsEmpty
        && IsValueLike(type)
        && type.GetMembers(nameof(Equals)).All(static member => member.IsImplicitlyDeclared);

    private static bool IsValueLike(ITypeSymbol type) => type.IsRecord || type.TypeKind is TypeKind.Struct;
}
