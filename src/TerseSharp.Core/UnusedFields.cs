using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal sealed class UnusedFields
{
    private readonly SemanticModel model;
    private readonly Dictionary<ISymbol, FieldUse> missing = [with(SymbolEqualityComparer.Default)];
    private readonly HashSet<string> names = [with(StringComparer.Ordinal)];
    private int unproven;

    private UnusedFields(SemanticModel model) => this.model = model;

    public static bool AreRuledOut(SemanticModel model, CancellationToken cancellationToken)
    {
        var root = model.SyntaxTree.GetRoot(cancellationToken);
        var fields = new UnusedFields(model);

        foreach (var field in root.DescendantNodes(static node => node is not (BlockSyntax or ArrowExpressionClauseSyntax)).OfType<BaseFieldDeclarationSyntax>())
            fields.Declare(field, cancellationToken);

        return fields.unproven is 0 || root.DescendantNodes().OfType<IdentifierNameSyntax>().Any(name => fields.IsLastProof(name, cancellationToken));
    }

    private void Declare(BaseFieldDeclarationSyntax field, CancellationToken cancellationToken)
    {
        foreach (var variable in field.Declaration.Variables)
        {
            if (model.GetDeclaredSymbol(variable, cancellationToken) is not { } symbol || Needed(symbol, variable) is not (var needed and not FieldUse.None))
                continue;

            missing[symbol] = needed;
            names.Add(symbol.Name);
            unproven++;
        }
    }

    private static FieldUse Needed(ISymbol symbol, VariableDeclaratorSyntax variable) => symbol switch
    {
        IFieldSymbol { IsConst: true } => FieldUse.None,
        IFieldSymbol { RefKind: not RefKind.None } => FieldUse.Unprovable,
        IFieldSymbol field => (variable.Initializer is null ? FieldUse.Write : FieldUse.None) | (field.DeclaredAccessibility is Accessibility.Private ? FieldUse.Read : FieldUse.None),
        _ => FieldUse.Read,
    };

    private bool IsLastProof(IdentifierNameSyntax name, CancellationToken cancellationToken)
    {
        if (!names.Contains(name.Identifier.ValueText) || FieldUses.Of(name) is not (var use and not FieldUse.None))
            return false;

        if (model.GetSymbolInfo(name, cancellationToken).Symbol?.OriginalDefinition is not { } used || !missing.TryGetValue(used, out var needed) || needed is FieldUse.None)
            return false;

        missing[used] = needed & ~use;

        return missing[used] is FieldUse.None && --unproven is 0;
    }
}
