using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

internal static class WholeOnly
{
    private const string EntryPoint = "Main";
    private const string Compliance = "CLSCompliantAttribute";

    public static bool MayReport(SemanticModel model, CancellationToken cancellationToken) =>
        !model.SyntaxTree.Options.Errors.IsEmpty
        || IsJudgedAsOne(model.Compilation)
        || model.SyntaxTree.GetRoot(cancellationToken).DescendantNodes(IsOuter).Any(node => IsJudgedWithOthers(node, model, cancellationToken));

    private static bool IsJudgedAsOne(Compilation compilation) =>
        compilation.Options.MainTypeName is not null || compilation.Assembly.GetAttributes().Any(static attribute => attribute.AttributeClass?.Name is Compliance);

    private static bool IsOuter(SyntaxNode node) => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax;

    private static bool IsJudgedWithOthers(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken) => node switch
    {
        GlobalStatementSyntax => true,
        MethodDeclarationSyntax { Identifier.ValueText: EntryPoint } => true,
        MethodDeclarationSyntax { AttributeLists.Count: > 0 } method => method.AttributeLists.SelectMany(static list => list.Attributes).Any(IsInterception),
        TypeDeclarationSyntax type => type.Modifiers.Any(SyntaxKind.PartialKeyword) && IsConstructedElsewhere(type, model, cancellationToken),
        _ => false,
    };

    private static bool IsInterception(AttributeSyntax attribute) =>
        attribute.Name.GetLastToken().ValueText is "InterceptsLocation" or "InterceptsLocationAttribute";

    private static bool IsInitialized(MemberDeclarationSyntax member) => member switch
    {
        PropertyDeclarationSyntax { Initializer: not null } => true,
        BaseFieldDeclarationSyntax field => field.Declaration.Variables.Any(static variable => variable.Initializer is not null),
        _ => false,
    };

    private static bool IsConstructedElsewhere(TypeDeclarationSyntax type, SemanticModel model, CancellationToken cancellationToken)
    {
        var initializes = type.Members.Any(IsInitialized);

        return model.GetDeclaredSymbol(type, cancellationToken) is { } declared
            && declared.Constructors
                .SelectMany(static constructor => constructor.DeclaringSyntaxReferences)
                .Any(reference => reference.SyntaxTree != model.SyntaxTree && (initializes || reference.GetSyntax(cancellationToken) is TypeDeclarationSyntax));
    }
}
