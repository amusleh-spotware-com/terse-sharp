using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal enum ContractKind
{
    Type,
    Class,
    Struct,
    Interface,
    Enum,
    EnumMember,
}

internal sealed record TypeContract(ContractKind Kind, string Name, string? Base, string Demand)
{
    public bool DemandsAttribute { get; init; }

    public BanScope Scope { get; init; } = BanScope.Everywhere;

    public string Shown => DemandsAttribute ? "[" + Demand + "]" : Demand;

    public bool Covers(ISymbol symbol, string path) => IsSubject(symbol) && Scope.Covers(path) && IsBased(symbol);

    public bool IsMetBy(ISymbol symbol) => DemandsAttribute
        ? NamedTypes.Carries(symbol, Demand)
        : symbol is INamedTypeSymbol type && (NamedTypes.IsNamed(type, Demand) || NamedTypes.IsBasedOn(type, Demand));

    private bool IsSubject(ISymbol symbol) => IsKind(symbol) && TypeFacts.IsLike(Name, symbol.Name);

    private bool IsBased(ISymbol symbol) => Base is null || (symbol is INamedTypeSymbol type && NamedTypes.IsBasedOn(type, Base));

    private bool IsKind(ISymbol symbol) => (Kind, symbol) switch
    {
        (ContractKind.EnumMember, IFieldSymbol) => true,
        (ContractKind.Type, INamedTypeSymbol { IsStatic: false }) => true,
        (ContractKind.Class, INamedTypeSymbol { TypeKind: TypeKind.Class, IsStatic: false }) => true,
        (ContractKind.Struct, INamedTypeSymbol { TypeKind: TypeKind.Struct }) => true,
        (ContractKind.Interface, INamedTypeSymbol { TypeKind: TypeKind.Interface }) => true,
        (ContractKind.Enum, INamedTypeSymbol { TypeKind: TypeKind.Enum }) => true,
        _ => false,
    };
}
