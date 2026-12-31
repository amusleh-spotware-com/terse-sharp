using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using TerseSharp.Core.Impact;

namespace TerseSharp.Core;

internal static class WholeOnly
{
    private const string EntryPoint = "Main";
    private const string Compliance = "CLSCompliantAttribute";

    public static bool MayReport(SemanticModel model, CancellationToken cancellationToken) =>
        IsJudgedAsOne(model.Compilation) || NeedsOthers(model, cancellationToken);

    public static bool NeedsOthers(SemanticModel model, CancellationToken cancellationToken, bool splits = true) =>
        !model.SyntaxTree.Options.Errors.IsEmpty
        || model.SyntaxTree.GetRoot(cancellationToken).DescendantNodes(IsOuter).Any(node => (splits || node is not TypeDeclarationSyntax) && IsJudgedWithOthers(node, model, cancellationToken));

    public static bool MayMove(Compilation compilation, SyntaxTree[] trees, CancellationToken cancellationToken) =>
        compilation.Options.MainTypeName is not null || Array.Exists(trees, tree => NeedsOthers(compilation.ModelOf(tree), cancellationToken));

    public static bool IsCompliant(Compilation compilation) => compilation.Assembly
        .GetAttributes()
        .Any(static attribute => attribute.AttributeClass?.Name is Compliance && attribute.ConstructorArguments is not [{ Value: false }]);

    private static bool IsJudgedAsOne(Compilation compilation) => compilation.Options.MainTypeName is not null || IsCompliant(compilation);

    private static bool IsOuter(SyntaxNode node) => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax;

    private static bool IsJudgedWithOthers(SyntaxNode node, SemanticModel model, CancellationToken cancellationToken) => node switch
    {
        GlobalStatementSyntax => true,
        MethodDeclarationSyntax { Identifier.ValueText: EntryPoint } => true,
        MethodDeclarationSyntax { AttributeLists.Count: > 0 } method => method.AttributeLists.SelectMany(static list => list.Attributes).Any(IsInterception),
        TypeDeclarationSyntax type => type.Modifiers.Any(SyntaxKind.PartialKeyword) && IsSplit(type, model, cancellationToken),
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

    private static bool IsSplit(TypeDeclarationSyntax type, SemanticModel model, CancellationToken cancellationToken) =>
        Continued(type, model, cancellationToken) is { } declared && (IsCompliant(model.Compilation) || IsConstructedElsewhere(declared, type, cancellationToken));

    private static INamedTypeSymbol? Continued(TypeDeclarationSyntax type, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetDeclaredSymbol(type, cancellationToken) is { } declared && declared.DeclaringSyntaxReferences.Any(reference => reference.SyntaxTree != type.SyntaxTree) ? declared : null;

    private static bool IsConstructedElsewhere(INamedTypeSymbol declared, TypeDeclarationSyntax type, CancellationToken cancellationToken)
    {
        var initializes = type.Members.Any(IsInitialized);

        return declared.Constructors
            .SelectMany(static constructor => constructor.DeclaringSyntaxReferences)
            .Any(reference => reference.SyntaxTree != type.SyntaxTree && (initializes || reference.GetSyntax(cancellationToken) is TypeDeclarationSyntax));
    }
}
