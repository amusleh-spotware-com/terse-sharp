using System.Collections.Frozen;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class MutableByDesign
{
    private static readonly string[] Suffixes = ["Options", "Settings", "Configuration", "Config", "Builder", "Model", "Entity"];

    private static readonly string[] Contexts = ["Microsoft.EntityFrameworkCore.DbContext", "System.Data.Entity.DbContext"];

    private static readonly FrozenSet<string> Harmless = new[]
    {
        "ObsoleteAttribute", "DebuggerDisplayAttribute", "DebuggerTypeProxyAttribute", "EditorBrowsableAttribute", "ExcludeFromCodeCoverageAttribute", "SuppressMessageAttribute",
    }.ToFrozenSet(StringComparer.Ordinal);

    public static bool Covers(INamedTypeSymbol type, RuleContext context) =>
        IsNamedSo(type) || IsReadByAFramework(type) || IsEntity(type, context);

    public static bool IsMarked(ISymbol symbol) =>
        symbol.GetAttributes().Any(static attribute => attribute.AttributeClass is { } marker && !Harmless.Contains(marker.Name));

    private static bool IsNamedSo(INamedTypeSymbol type) =>
        Suffixes.Any(suffix => type.Name.EndsWith(suffix, StringComparison.Ordinal)) || !type.GetMembers("Build").IsEmpty;

    private static bool IsReadByAFramework(INamedTypeSymbol type) =>
        HasMarkedMember(type) || IsObserved(type) || HasForeignBase(type);

    private static bool HasMarkedMember(INamedTypeSymbol type) =>
        IsMarked(type) || type.GetMembers().Any(static member => member is IFieldSymbol { IsStatic: false } or IPropertySymbol { IsStatic: false } && IsMarked(member));

    private static bool IsObserved(INamedTypeSymbol type) =>
        type.AllInterfaces.Any(static contract => contract.Name is "INotifyPropertyChanged" or "INotifyPropertyChanging");

    private static bool HasForeignBase(INamedTypeSymbol type) =>
        type.BaseType is { SpecialType: SpecialType.None } parent && (parent.DeclaringSyntaxReferences.IsEmpty || HasForeignBase(parent));

    private static bool IsEntity(INamedTypeSymbol type, RuleContext context)
    {
        var settable = type.GetMembers().OfType<IPropertySymbol>().Where(static property => property.SetMethod is { IsInitOnly: false }).ToArray();

        return settable.Any(static property => property.IsVirtual)
            || (settable.Any(static property => property.Name.EndsWith("Id", StringComparison.Ordinal)) && UsesEntityFramework(context));
    }

    private static readonly ConditionalWeakTable<Solution, StrongBox<bool>> Known = [];

    private static bool UsesEntityFramework(RuleContext context) =>
        Contexts.Any(context.References)
        || (context.Project is { } owner && Known.GetValue(owner.Solution, static solution => new(solution.Projects.SelectMany(static project => project.MetadataReferences).Any(static reference => IsEntityFramework(reference.Display)))).Value);

    private static bool IsEntityFramework(string? assembly) =>
        Path.GetFileName(assembly.AsSpan()) is "Microsoft.EntityFrameworkCore.dll" or "EntityFramework.dll";
}
