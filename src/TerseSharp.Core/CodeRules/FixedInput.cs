using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class FixedInput
{
    public static bool IsFixed(ExpressionSyntax built, RuleContext context) => built.DescendantNodesAndSelf()
        .OfType<SimpleNameSyntax>()
        .Where(static name => name.Parent is not NameColonSyntax)
        .All(name => IsFixedName(name, built, context));

    private static bool IsFixedName(SimpleNameSyntax name, ExpressionSyntax built, RuleContext context) => context.SymbolOf(name) switch
    {
        INamespaceOrTypeSymbol => true,
        ILocalSymbol local => local.IsConst,
        IParameterSymbol parameter => parameter.DeclaringSyntaxReferences.Any(declared => built.Span.Contains(declared.Span)),
        IFieldSymbol field => field.IsConst || (field.IsStatic ? field.IsReadOnly : IsMember(name)),
        IPropertySymbol property => property.IsStatic ? IsShared(property) : IsMember(name),
        IMethodSymbol { ContainingType.Name: "SearchValues" or "CompositeFormat" or "FrozenDictionary" or "FrozenSet" or nameof(Enumerable) or nameof(MemoryExtensions) } => true,
        _ => false,
    };

    private static bool IsShared(IPropertySymbol property) => property is { ContainingType.Name: nameof(StringComparer), Name: not "CurrentCulture" and not "CurrentCultureIgnoreCase" } or { Name: "InvariantCulture" };

    private static bool IsMember(SimpleNameSyntax name) => name.Parent is MemberAccessExpressionSyntax access && access.Name == name;
}
