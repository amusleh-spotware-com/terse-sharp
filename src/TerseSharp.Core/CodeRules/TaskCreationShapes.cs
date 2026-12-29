using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class TaskCreationShapes
{
    private const string OptionsType = "System.Threading.Tasks.TaskCreationOptions";

    private const string SafeOption = nameof(TaskCreationOptions.RunContinuationsAsynchronously);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.AsyncShape, [SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Created),
    ];

    private static ImmutableArray<RuleHit> Created(SyntaxNode node, RuleContext context)
    {
        if (node is not BaseObjectCreationExpressionSyntax created || !MayCreateTask(created))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        var type = context.TypeOf(created) ?? context.ConvertedTypeOf(created);

        return type switch
        {
            { Name: nameof(Task) } when TaskTypes.IsTask(type) => Cold(created, type),
            { Name: nameof(TaskCompletionSource) } when TaskTypes.IsInTasks(type) => Inline(created, type, context),
            _ => [],
        };
    }

    private static bool MayCreateTask(BaseObjectCreationExpressionSyntax created) =>
        created is not ObjectCreationExpressionSyntax { Type: var type } || type.ToString().Contains(nameof(Task), StringComparison.Ordinal);

    private static ImmutableArray<RuleHit> Cold(BaseObjectCreationExpressionSyntax created, ITypeSymbol type) => IsStartedByHand(created)
        ? []
        : [new(string.Create(CultureInfo.InvariantCulture, $"creates a {Named(type)} that does not start by itself"), "call Task.Run with the same delegate")];

    private static bool IsStartedByHand(BaseObjectCreationExpressionSyntax created) => created.FirstAncestorOrSelf<TypeDeclarationSyntax>()?
        .DescendantNodes()
        .OfType<InvocationExpressionSyntax>()
        .Any(static call => CallSyntax.NameOf(call.Expression) switch
        {
            "RunSynchronously" => true,
            "Start" => call.ArgumentList.Arguments.Count > 0,
            _ => false,
        }) is true;

    private static ImmutableArray<RuleHit> Inline(BaseObjectCreationExpressionSyntax created, ITypeSymbol type, RuleContext context)
    {
        if (IsSafe(created, context) || !context.Resolves(OptionsType, SafeOption))
            return [];

        var fix = created.ArgumentList is { Arguments.Count: > 0 }
            ? "add TaskCreationOptions." + SafeOption + " to the constructor arguments"
            : string.Create(CultureInfo.InvariantCulture, $"new {Named(type)}(TaskCreationOptions.{SafeOption})");

        return [new(Named(type) + " runs its continuations inside the call that completes it", fix)];
    }

    private static bool IsSafe(BaseObjectCreationExpressionSyntax created, RuleContext context) =>
        created.ArgumentList?.Arguments.FirstOrDefault(argument => RuleGuards.IsNamed(context.TypeOf(argument.Expression), OptionsType)) is { } options
            && !IsKnownUnsafe(options.Expression, context);

    private static bool IsKnownUnsafe(ExpressionSyntax options, RuleContext context) =>
        context.ConstantOf(options) is { HasValue: true, Value: int value } && !((TaskCreationOptions)value).HasFlag(TaskCreationOptions.RunContinuationsAsynchronously);

    private static string Named(ITypeSymbol type) => type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat);
}
