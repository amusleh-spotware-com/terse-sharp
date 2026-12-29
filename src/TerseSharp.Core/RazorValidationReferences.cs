using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal static class RazorValidationReferences
{
    public static IEnumerable<RazorFinding> Judge(RazorValidationPage page, CancellationToken cancellationToken) => page.Document.Elements
        .SelectMany(static element => element.Attributes)
        .Select(attribute => (attribute.Name is "@ref" ? Early(page, attribute, cancellationToken) : Bound(page, attribute))?.PlacedOn(page, attribute.Line))
        .OfType<RazorFinding>();

    private static RazorFault? Early(RazorValidationPage page, RazorAttributeInfo captured, CancellationToken cancellationToken) =>
        Starts(page, cancellationToken).FirstOrDefault(method => Reads(page, method, captured.Expression.Trim())) is { } method
            ? new("RZR016", "@ref " + captured.Expression, "READ_TOO_EARLY", method.Identifier.ValueText + " uses it before the first render sets it - use it in OnAfterRenderAsync")
            : null;

    private static IEnumerable<MethodDeclarationSyntax> Starts(RazorValidationPage page, CancellationToken cancellationToken) => page.Component is null
        ? []
        : page.Component.GetMembers("OnInitialized")
            .Concat(page.Component.GetMembers("OnInitializedAsync"))
            .SelectMany(static member => member.DeclaringSyntaxReferences)
            .Select(declared => declared.GetSyntax(cancellationToken))
            .OfType<MethodDeclarationSyntax>();

    private static bool Reads(RazorValidationPage page, MethodDeclarationSyntax method, string name)
    {
        var paused = method.DescendantNodes().OfType<AwaitExpressionSyntax>().FirstOrDefault()?.Span.End ?? int.MaxValue;

        return method.DescendantNodes()
            .OfType<IdentifierNameSyntax>()
            .Where(use => use.SpanStart < paused && string.Equals(use.Identifier.ValueText, name, StringComparison.Ordinal))
            .Any(use => IsDereferenced(use) && IsCertain(use, method) && IsMember(page.Tags.Compilation, use));
    }

    private static bool IsDereferenced(IdentifierNameSyntax use) =>
        RenderRequest.Whole(use) is { Parent: MemberAccessExpressionSyntax access } whole && access.Expression == whole;

    private static bool IsCertain(IdentifierNameSyntax use, MethodDeclarationSyntax method) =>
        StraightPath.FunctionOf(use) == method && StraightPath.Reaches(use, method);

    private static bool IsMember(Compilation? compilation, IdentifierNameSyntax use) =>
        compilation?.ContainsSyntaxTree(use.SyntaxTree) is true
        && compilation.GetSemanticModel(use.SyntaxTree).GetSymbolInfo(use).Symbol is IFieldSymbol or IPropertySymbol;

    private static RazorFault? Bound(RazorValidationPage page, RazorAttributeInfo attribute) =>
        IsBind(attribute.Name) && page.Member(attribute.Expression.Trim()) is IPropertySymbol property && IsParentOwned(page, property)
            ? new("RZR018", attribute.Name, "BINDS_PARAMETER", "writes the component's own parameter " + property.Name + ", and the parent's next render puts the old value back - bind a private field")
            : null;

    private static bool IsBind(string name) =>
        name is "@bind" || (name.StartsWith("@bind-", StringComparison.Ordinal) && !name.Contains(':', StringComparison.Ordinal));

    private static bool IsParentOwned(RazorValidationPage page, IPropertySymbol property) =>
        BlazorTypes.Has(property, BlazorTypes.Parameter) && page.Member(property.Name + "Changed") is null && !page.Document.Routes.Any();
}
