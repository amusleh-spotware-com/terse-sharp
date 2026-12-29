using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class BackgroundRenders
{
    public static ImmutableArray<RuleHit> Judge(SyntaxNode node, RuleContext context)
    {
        if (RenderRequest.Named(node) is not { } request || StarterOf(RenderRequest.WorkOf(request), context) is not { } starter)
            return [];

        if (!RenderRequest.IsRenderer(request, context))
            return [];

        return [new("calls StateHasChanged from " + starter + ", off the renderer's thread", "InvokeAsync(StateHasChanged)") { Advisory = BlazorTypes.RunsInBrowser(context) }];
    }

    private static string? StarterOf(SyntaxNode? work, RuleContext context) => work switch
    {
        null => null,
        MethodDeclarationSyntax method => UsesOf(method).Select(use => StarterOf(use, method, context)).FirstOrDefault(static starter => starter is not null),
        _ => BackgroundWork.StarterOf(work, context),
    };

    private static IEnumerable<IdentifierNameSyntax> UsesOf(MethodDeclarationSyntax method) => ChecksAccess(method)
        ? []
        : (method.FirstAncestorOrSelf<ClassDeclarationSyntax>()?.DescendantNodes() ?? [])
            .OfType<IdentifierNameSyntax>()
            .Where(name => string.Equals(name.Identifier.ValueText, method.Identifier.ValueText, StringComparison.Ordinal));

    private static string? StarterOf(IdentifierNameSyntax use, MethodDeclarationSyntax method, RuleContext context) =>
        RenderRequest.WorkOf(RenderRequest.Whole(use)) is { } work and not MethodDeclarationSyntax && Names(use, method, context)
            ? BackgroundWork.StarterOf(work, context)
            : null;

    private static bool Names(IdentifierNameSyntax use, MethodDeclarationSyntax method, RuleContext context) =>
        context.Model is null || SymbolEqualityComparer.Default.Equals(context.SymbolOf(use), context.DeclaredBy(method));

    private static bool ChecksAccess(MethodDeclarationSyntax method) => method
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Any(static call => CallSyntax.NameOf(call.Expression) is "CheckAccess");
}
