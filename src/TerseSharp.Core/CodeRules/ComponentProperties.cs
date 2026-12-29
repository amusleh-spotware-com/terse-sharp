using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class ComponentProperties
{
    private const string Inject = "Microsoft.AspNetCore.Components.InjectAttribute";

    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (node is not PropertyDeclarationSyntax { AttributeLists.Count: > 0 } property || !MarkersOf(property).Any(IsKnown))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.DeclaredBy(property) is IPropertySymbol symbol && BlazorTypes.IsComponent(symbol.ContainingType)
            ? [.. Faults(symbol, context).OfType<RuleHit>().Select(hit => hit with { At = property.Type })]
            : [];
    }

    public static IEnumerable<string> MarkersOf(PropertyDeclarationSyntax property) =>
        property.AttributeLists.SelectMany(static list => list.Attributes).Select(MarkerOf);

    public static string MarkerOf(AttributeSyntax attribute)
    {
        var name = attribute.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax aliased => aliased.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => "",
        };

        return name.EndsWith(nameof(Attribute), StringComparison.Ordinal) ? name[..^nameof(Attribute).Length] : name;
    }

    private static bool IsKnown(string marker) => marker is "PersistentState" or "Parameter" or "Inject" or "CascadingParameter";

    private static RuleHit?[] Faults(IPropertySymbol property, RuleContext context) =>
        [Unsaved(property), HandlerParameters.Fault(property), SharedContext(property, context), Requestless(property)];

    private static RuleHit? Unsaved(IPropertySymbol property) =>
        property.DeclaredAccessibility is not Accessibility.Public && BlazorTypes.Has(property, "Microsoft.AspNetCore.Components.PersistentStateAttribute")
            ? new("[PersistentState] on " + property.Name + ", which is not public, throws when the component is created", "make " + property.Name + " public")
            : null;

    private static RuleHit? SharedContext(IPropertySymbol property, RuleContext context)
    {
        if (!RuleGuards.IsOrDerivesFrom(property.Type, "Microsoft.EntityFrameworkCore.DbContext") || !BlazorTypes.Has(property, Inject))
            return null;

        return BlazorTypes.IsRequestBound(property.ContainingType) || !context.Resolves("Microsoft.EntityFrameworkCore.IDbContextFactory`1")
            ? null
            : new("injects " + property.Type.Name + ", which lives as long as the circuit and is shared by overlapping events", "inject IDbContextFactory<" + property.Type.Name + "> and create one context per operation") { Advisory = true };
    }

    private static RuleHit? Requestless(IPropertySymbol property) =>
        NeedsRequest(property.Type) && BlazorTypes.Has(property.ContainingType, "Microsoft.AspNetCore.Components.RenderModeAttribute")
            ? new("uses " + property.Type.Name + " in an interactive component, which has no HTTP request after the first render", "use it on a statically rendered page or an endpoint, and pass the value in as a parameter") { Advisory = true }
            : null;

    private static bool NeedsRequest(ITypeSymbol type) =>
        RuleGuards.IsNamed(type, "Microsoft.AspNetCore.Http.HttpContext") || RuleGuards.IsNamed(type, "Microsoft.AspNetCore.Identity.SignInManager`1");
}
