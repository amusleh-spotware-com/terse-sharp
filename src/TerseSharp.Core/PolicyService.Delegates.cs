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
        var types = new DelegateTypes(model);

        CheckEach<MethodDeclarationSyntax>(root, PolicyRule.DelegateReturn, scope, method => ReturnedLambda(method, types));
        CheckEach<AnonymousFunctionExpressionSyntax>(root, PolicyRule.ConstantLambda, scope, lambda => ConstantLambda(lambda, model));
        CheckEach<VariableDeclaratorSyntax>(root, PolicyRule.LambdaLocal, scope, local => LambdaLocal(local, types));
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

    private static Measure? ReturnedLambda(MethodDeclarationSyntax method, DelegateTypes types) =>
        !method.Modifiers.Any(SyntaxKind.AsyncKeyword) && Returned(method).Any(returned => YieldsLambda(returned, types)) && types.IsDelegate(method.ReturnType)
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

    private static bool YieldsLambda(ExpressionSyntax? expression, DelegateTypes types) => types.Unwrapped(expression) switch
    {
        AnonymousFunctionExpressionSyntax => true,
        ConditionalExpressionSyntax conditional => YieldsLambda(conditional.WhenTrue, types) || YieldsLambda(conditional.WhenFalse, types),
        SwitchExpressionSyntax choice => choice.Arms.Any(arm => YieldsLambda(arm.Expression, types)),
        BinaryExpressionSyntax fallback when fallback.IsKind(SyntaxKind.CoalesceExpression) => YieldsLambda(fallback.Left, types) || YieldsLambda(fallback.Right, types),
        AssignmentExpressionSyntax assignment when StoresItsRight(assignment) => YieldsLambda(assignment.Right, types),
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

    private static Measure? LambdaLocal(VariableDeclaratorSyntax local, DelegateTypes types)
    {
        if (local.Parent is not VariableDeclarationSyntax { Parent: LocalDeclarationStatementSyntax statement } declaration || !IsInsideType(statement))
            return null;

        var given = Given(local.Initializer?.Value, types);

        if (given is LocalUse.Other || VisibleIn(statement) is not { } visible || !types.IsDelegate(declaration.Type))
            return null;

        LocalUse[] uses = [given, .. References(visible, local.Identifier.ValueText).Select(reference => Use(reference, types))];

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

    private static LocalUse Use(IdentifierNameSyntax reference, DelegateTypes types)
    {
        var carried = Carried(reference);

        return carried.Parent switch
        {
            ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" } } } => LocalUse.GivenNothing,
            ArgumentSyntax { RefKindKeyword.RawKind: 0 } or ReturnStatementSyntax or ExpressionElementSyntax => LocalUse.HandedOn,
            AssignmentExpressionSyntax assignment when assignment.Left != carried => LocalUse.HandedOn,
            AssignmentExpressionSyntax assignment when StoresItsRight(assignment) => Given(assignment.Right, types),
            _ => LocalUse.Other,
        };
    }

    private static LocalUse Given(ExpressionSyntax? value, DelegateTypes types) => types.Unwrapped(value) switch
    {
        null or ThrowExpressionSyntax => LocalUse.GivenNothing,
        LiteralExpressionSyntax literal when literal.Kind() is SyntaxKind.NullLiteralExpression or SyntaxKind.DefaultLiteralExpression => LocalUse.GivenNothing,
        AnonymousFunctionExpressionSyntax => LocalUse.GivenLambda,
        ConditionalExpressionSyntax conditional => Either(Given(conditional.WhenTrue, types), Given(conditional.WhenFalse, types)),
        SwitchExpressionSyntax choice => choice.Arms.Select(arm => Given(arm.Expression, types)).Aggregate(LocalUse.GivenNothing, Either),
        BinaryExpressionSyntax fallback when fallback.IsKind(SyntaxKind.CoalesceExpression) => Either(Given(fallback.Left, types), Given(fallback.Right, types)),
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

    public static bool NeedsModel(SyntaxNode root, string path, PolicyOptions options)
    {
        var scoped = PolicyScope.For(options, path).Options;

        return NamesConstant(root, path, options)
            || Holds<MethodDeclarationSyntax>(root, scoped, PolicyRule.DelegateReturn, static method => ReturnedLambda(method, DelegateTypes.Candidates))
            || Holds<VariableDeclaratorSyntax>(root, scoped, PolicyRule.LambdaLocal, static local => LambdaLocal(local, DelegateTypes.Candidates));
    }

    private static bool Holds<TNode>(SyntaxNode root, PolicyOptions options, PolicyRule rule, Func<TNode, Measure?> measure)
        where TNode : SyntaxNode =>
        options.Enforces(rule) && root.DescendantNodes().OfType<TNode>().Any(node => measure(node) is not null);

    private static bool StoresItsRight(AssignmentExpressionSyntax assignment) =>
        assignment.Kind() is SyntaxKind.SimpleAssignmentExpression or SyntaxKind.CoalesceAssignmentExpression;

    private static SyntaxNode Carried(SyntaxNode node) => node.Parent switch
    {
        ParenthesizedExpressionSyntax parenthesized => Carried(parenthesized),
        PostfixUnaryExpressionSyntax postfix when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression) => Carried(postfix),
        _ => node,
    };

    private readonly record struct DelegateTypes(SemanticModel? Model, bool Assumed = false)
    {
        public static DelegateTypes Candidates { get; } = new(null, Assumed: true);

        public bool IsDelegate(TypeSyntax type) =>
            type is NullableTypeSyntax nullable ? IsDelegate(nullable.ElementType) : Resolved(type) ?? Reads(type);

        public ExpressionSyntax? Unwrapped(ExpressionSyntax? expression) => Bare(expression) switch
        {
            BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [{ Expression: { } given }] } creation when Resolved(creation) ?? Assumed => Bare(given),
            var bare => bare,
        };

        private bool Reads(TypeSyntax type) =>
            Assumed ? MayBeDelegate(type) : type is NameSyntax name && Rightmost(name) is "Func" or "Action" or "Predicate" or "Comparison" or "Converter" or "EventHandler" or "var";

        private bool? Resolved(ExpressionSyntax typed) =>
            Model?.GetTypeInfo(typed) is { } info && (info.Type ?? info.ConvertedType) is { TypeKind: not TypeKind.Error and var kind }
                ? kind is TypeKind.Delegate
                : null;
    }
}
