using Microsoft.CodeAnalysis;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.Core;

internal sealed record RazorTags(RazorDocument Document, Compilation? Compilation, IReadOnlyList<string> Scopes)
{
    public INamedTypeSymbol? TypeOf(RazorElement element) =>
        Compilation is null || !element.LooksLikeComponent ? null : RazorSemantics.Resolve(Compilation, Scopes, element.TagName);

    public bool IsEditForm(RazorElement element) => RuleGuards.IsNamed(TypeOf(element), "Microsoft.AspNetCore.Components.Forms.EditForm");

    public bool IsBuiltIn(RazorElement element) =>
        TypeOf(element)?.ContainingNamespace.ToDisplayString().StartsWith("Microsoft.AspNetCore.Components", StringComparison.Ordinal) is true;

    public IEnumerable<RazorElement> ComponentsIn(RazorElement form) =>
        Document.Elements.Where(element => element.LooksLikeComponent && element.Path.StartsWith(form.Path + "/", StringComparison.Ordinal));
}

internal sealed record RazorFault(string Code, string Subject, string Verdict, string Detail)
{
    public RazorFinding PlacedOn(RazorValidationPage page, int line) => new(Code, page.Relative, line, Subject, Verdict, Detail);
}

internal sealed record RazorValidationPage(RazorTags Tags, string Relative, INamedTypeSymbol? Self)
{
    public RazorDocument Document => Tags.Document;

    public INamedTypeSymbol? Component { get; } = Self is null ? null : Tags.Compilation?.GetTypeByMetadataName(RuleGuards.FullName(Self)) ?? Self;

    public static IReadOnlyList<RazorFinding> FindingsOf(RazorContext context, CancellationToken cancellationToken) =>
        new RazorValidationPage(new(context.Document, context.Compilation, context.Scopes), context.Relative, context.Self).Findings(cancellationToken);

    public IReadOnlyList<RazorFinding> Findings(CancellationToken cancellationToken) =>
        Path.GetExtension(Document.Path.AsSpan()).Equals(".razor", StringComparison.OrdinalIgnoreCase)
            ?
            [
                .. RazorValidationRoutes.Judge(this),
                .. RazorValidationForms.Judge(this),
                .. RazorValidationStaticForms.Judge(this),
                .. RazorValidationReferences.Judge(this, cancellationToken),
                .. RazorValidationCode.Judge(this, cancellationToken),
            ]
            : [];

    public ISymbol? Member(string name) =>
        Component is null ? null : BlazorTypes.Own(Component).SelectMany(type => type.GetMembers(name)).FirstOrDefault();
}
