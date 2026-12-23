using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core;

public static partial class PolicyService
{
    private const int ShownSourceLength = 60;
    private const string Clipped = "...";
    private const string InsteadOf = "instead of";

    private enum LocalUse
    {
        HandedOn,
        GivenLambda,
        GivenNothing,
        Other,
    }

    public static bool NamesConstant(SyntaxNode root, string path, PolicyOptions options) =>
        PolicyScope.For(options, path).Options.Enforces(PolicyRule.ConstantLambda)
        && root.DescendantNodes().OfType<AnonymousFunctionExpressionSyntax>().Any(static lambda => WrappedValue(lambda) is IdentifierNameSyntax or MemberAccessExpressionSyntax);

    private static void Delegates(SyntaxNode root, Scope scope, SemanticModel? model)
    {
        CheckEach<MethodDeclarationSyntax>(root, PolicyRule.DelegateReturn, scope, ReturnedLambda);
        CheckEach<AnonymousFunctionExpressionSyntax>(root, PolicyRule.ConstantLambda, scope, lambda => ConstantLambda(lambda, model));
        CheckEach<VariableDeclaratorSyntax>(root, PolicyRule.LambdaLocal, scope, LambdaLocal);
        CheckEach<LocalFunctionStatementSyntax>(root, PolicyRule.LocalFunctions, scope, LocalFunction);
    }

    private static void CheckEach<TNode>(SyntaxNode root, PolicyRule rule, Scope scope, Func<TNode, Measure?> measure)
        where TNode : SyntaxNode
    {
        if (!scope.Options.Enforces(rule))
            return;

        foreach (var node in root.DescendantNodes().OfType<TNode>())
            scope.Check(rule, node, measure(node));
    }

    private static Measure? ReturnedLambda(MethodDeclarationSyntax method) =>
        !method.Modifiers.Any(SyntaxKind.AsyncKeyword) && MayBeDelegate(method.ReturnType) && Returned(method).Any(YieldsLambda)
            ? new Measure(string.Create(CultureInfo.InvariantCulture, $"returns a lambda as {Shown(method.ReturnType)}"), "a value or a named method", InsteadOf)
            : null;

    private static IEnumerable<ExpressionSyntax?> Returned(MethodDeclarationSyntax method) =>
        method.ExpressionBody is { } arrow
            ? [arrow.Expression]
            : method.Body?.DescendantNodes(static node => node is not (AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax))
                .OfType<ReturnStatementSyntax>()
                .Select(static statement => statement.Expression) ?? [];

    private static bool MayBeDelegate(TypeSyntax type) => type switch
    {
        NullableTypeSyntax nullable => MayBeDelegate(nullable.ElementType),
        NameSyntax name => Rightmost(name) is not ("Expression" or "LambdaExpression" or "Delegate" or "MulticastDelegate" or "Object"),
        _ => false,
    };

    private static bool YieldsLambda(ExpressionSyntax? expression) => Bare(expression) switch
    {
        AnonymousFunctionExpressionSyntax => true,
        ConditionalExpressionSyntax conditional => YieldsLambda(conditional.WhenTrue) || YieldsLambda(conditional.WhenFalse),
        SwitchExpressionSyntax choice => choice.Arms.Any(static arm => YieldsLambda(arm.Expression)),
        BinaryExpressionSyntax fallback when fallback.IsKind(SyntaxKind.CoalesceExpression) => YieldsLambda(fallback.Left) || YieldsLambda(fallback.Right),
        _ => false,
    };

    private static ExpressionSyntax? Bare(ExpressionSyntax? expression) => expression switch
    {
        ParenthesizedExpressionSyntax parenthesized => Bare(parenthesized.Expression),
        CastExpressionSyntax cast => Bare(cast.Expression),
        PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression) => Bare(postfix.Operand),
        _ => expression,
    };

    private static Measure? ConstantLambda(AnonymousFunctionExpressionSyntax lambda, SemanticModel? model) =>
        WrappedValue(lambda) is { } value && IsConstant(value, model)
            ? new Measure(string.Create(CultureInfo.InvariantCulture, $"a lambda that only returns {Shown(value)}"), "the value itself", InsteadOf)
            : null;

    private static ExpressionSyntax? WrappedValue(AnonymousFunctionExpressionSyntax lambda) => lambda switch
    {
        not (ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 0 } or AnonymousMethodExpressionSyntax { ParameterList.Parameters.Count: 0 }) => null,
        { ExpressionBody: { } expression } => Bare(expression),
        { Block.Statements: [ReturnStatementSyntax { Expression: { } returned }] } => Bare(returned),
        _ => null,
    };

    private static bool IsConstant(ExpressionSyntax value, SemanticModel? model) => value switch
    {
        LiteralExpressionSyntax => true,
        PrefixUnaryExpressionSyntax { Operand: LiteralExpressionSyntax } signed => signed.Kind() is SyntaxKind.UnaryMinusExpression or SyntaxKind.UnaryPlusExpression,
        IdentifierNameSyntax or MemberAccessExpressionSyntax when model is not null => model.GetSymbolInfo(value).Symbol is IFieldSymbol { IsConst: true },
        IdentifierNameSyntax name => IsConstantOfItsType(name),
        _ => false,
    };

    private static bool IsConstantOfItsType(IdentifierNameSyntax name) =>
        name.FirstAncestorOrSelf<TypeDeclarationSyntax>() is { } type && DeclaresConstant(type, name.Identifier.ValueText) && !IsShadowed(name);

    private static bool DeclaresConstant(TypeDeclarationSyntax type, string name) => type.Members
        .OfType<FieldDeclarationSyntax>()
        .Where(static field => field.Modifiers.Any(SyntaxKind.ConstKeyword))
        .SelectMany(static field => field.Declaration.Variables)
        .Any(declared => IsNamed(declared.Identifier, name));

    private static bool IsShadowed(IdentifierNameSyntax name) =>
        name.FirstAncestorOrSelf<MemberDeclarationSyntax>() is { } member
        && member.DescendantTokens().Any(token => Declares(token, name.Identifier.ValueText));

    private static bool Declares(SyntaxToken token, string name) =>
        token.IsKind(SyntaxKind.IdentifierToken) && token.Parent is not IdentifierNameSyntax && IsNamed(token, name);

    private static bool IsNamed(SyntaxToken identifier, string name) =>
        string.Equals(identifier.ValueText, name, StringComparison.Ordinal);

    private static Measure? LambdaLocal(VariableDeclaratorSyntax local)
    {
        if (local.Parent is not VariableDeclarationSyntax { Parent: LocalDeclarationStatementSyntax statement } declaration || !MayBeDelegate(declaration.Type) || !IsInsideType(statement))
            return null;

        var given = Given(local.Initializer?.Value);

        if (given is LocalUse.Other || VisibleIn(statement) is not { } visible)
            return null;

        LocalUse[] uses = [given, .. References(visible, local.Identifier.ValueText).Select(Use)];

        return !uses.Contains(LocalUse.Other) && uses.Contains(LocalUse.GivenLambda) && uses.Contains(LocalUse.HandedOn)
            ? new Measure(string.Create(CultureInfo.InvariantCulture, $"lambda local '{local.Identifier.ValueText}' is only handed on"), "a named method", InsteadOf)
            : null;
    }

    private static SyntaxNode? VisibleIn(LocalDeclarationStatementSyntax statement) =>
        statement.Parent is SwitchSectionSyntax ? statement.Parent.Parent : statement.Parent;

    private static IEnumerable<IdentifierNameSyntax> References(SyntaxNode visible, string name) =>
        visible.DescendantNodes().OfType<IdentifierNameSyntax>().Where(reference => IsNamed(reference.Identifier, name) && !IsMemberName(reference));

    private static bool IsMemberName(IdentifierNameSyntax name) => name.Parent switch
    {
        MemberAccessExpressionSyntax access => access.Name == name,
        AssignmentExpressionSyntax { Parent: InitializerExpressionSyntax } assignment => assignment.Left == name,
        MemberBindingExpressionSyntax or NameColonSyntax or NameEqualsSyntax => true,
        _ => false,
    };

    private static LocalUse Use(IdentifierNameSyntax reference) => Outer(reference) switch
    {
        ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } } => LocalUse.GivenNothing,
        ArgumentSyntax { RefKindKeyword.RawKind: 0 } or ReturnStatementSyntax => LocalUse.HandedOn,
        AssignmentExpressionSyntax assignment when assignment.Left != reference => LocalUse.HandedOn,
        AssignmentExpressionSyntax assignment when assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) => Given(assignment.Right),
        _ => LocalUse.Other,
    };

    private static LocalUse Given(ExpressionSyntax? value) => Bare(value) switch
    {
        null or ThrowExpressionSyntax => LocalUse.GivenNothing,
        LiteralExpressionSyntax literal when literal.Kind() is SyntaxKind.NullLiteralExpression or SyntaxKind.DefaultLiteralExpression => LocalUse.GivenNothing,
        AnonymousFunctionExpressionSyntax => LocalUse.GivenLambda,
        ConditionalExpressionSyntax conditional => Either(Given(conditional.WhenTrue), Given(conditional.WhenFalse)),
        SwitchExpressionSyntax choice => choice.Arms.Select(static arm => Given(arm.Expression)).Aggregate(LocalUse.GivenNothing, Either),
        BinaryExpressionSyntax fallback when fallback.IsKind(SyntaxKind.CoalesceExpression) => Either(Given(fallback.Left), Given(fallback.Right)),
        _ => LocalUse.Other,
    };

    private static LocalUse Either(LocalUse first, LocalUse second) => (first, second) switch
    {
        (LocalUse.Other, _) or (_, LocalUse.Other) => LocalUse.Other,
        (LocalUse.GivenLambda, _) or (_, LocalUse.GivenLambda) => LocalUse.GivenLambda,
        _ => LocalUse.GivenNothing,
    };

    private static Measure? LocalFunction(LocalFunctionStatementSyntax function) =>
        IsInsideType(function)
            ? new Measure(string.Create(CultureInfo.InvariantCulture, $"local function '{function.Identifier.ValueText}'"), "a private method", InsteadOf)
            : null;

    private static bool IsInsideType(SyntaxNode node) => node.FirstAncestorOrSelf<BaseTypeDeclarationSyntax>() is not null;

    private static string Shown(SyntaxNode node)
    {
        var text = node.ToString();
        var lineEnd = text.AsSpan().IndexOfAny('\r', '\n');
        var line = lineEnd < 0 ? text.AsSpan() : text.AsSpan(0, lineEnd);

        return line.Length == text.Length && line.Length <= ShownSourceLength
            ? text
            : string.Concat(line[..Math.Min(line.Length, ShownSourceLength - Clipped.Length)], Clipped);
    }
}
