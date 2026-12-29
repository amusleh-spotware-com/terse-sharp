using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class WebPaths
{
    private static readonly string[] Slots = ["path", "physicalPath", "fileName", "sourceFileName", "destFileName"];

    private static readonly FrozenSet<string> Owners = FrozenSet.Create(StringComparer.Ordinal, "File", "Directory", "Results", "TypedResults");

    private static readonly FrozenSet<string> Creations = FrozenSet.Create(StringComparer.Ordinal, "FileStream", "StreamReader", "StreamWriter", "FileInfo");

    private static readonly FrozenSet<string> Openers = FrozenSet.Create(
        StringComparer.Ordinal,
        "System.IO.File", "System.IO.Directory", "System.IO.FileStream", "System.IO.StreamReader", "System.IO.StreamWriter", "System.IO.FileInfo",
        "Microsoft.AspNetCore.Http.Results", "Microsoft.AspNetCore.Http.TypedResults", AspNetTypes.ControllerBase);

    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression, SyntaxKind.ObjectCreationExpression, SyntaxKind.ImplicitObjectCreationExpression], Opened),
    ];

    private static ImmutableArray<RuleHit> Opened(SyntaxNode node, RuleContext context)
    {
        if (!MayOpen(node))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return context.SymbolOf(node) is IMethodSymbol target && Openers.Contains(RuleGuards.FullName(target.ContainingType)) && SentPath(node, target, context) is { } input
            ? [HitFor(input, IsWhole(input, PathsOf(node, target), context), context)]
            : [];
    }

    private static RuleHit HitFor(ExpressionSyntax input, bool isWhole, RuleContext context) => (WebInputs.IsUploadName(input, context), isWhole) switch
    {
        (true, _) => WebUploads.HitFor(input),
        (_, true) => new("opens the path in " + RuleGuards.Shown(input) + ", which the request chose, so it can name any file of the server", "refuse it unless Path.GetFullPath(" + RuleGuards.Shown(input) + ") starts with an allowed folder and a separator") { Advisory = true },
        _ => new("opens a path made from " + RuleGuards.Shown(input) + ", which the request chose, so .. can leave the folder", "use Path.GetFileName(" + RuleGuards.Shown(input) + "), or take Path.GetFullPath of the result and refuse it unless it starts with the folder and a separator") { Advisory = true },
    };

    private static bool IsWhole(ExpressionSyntax input, IEnumerable<ExpressionSyntax> paths, RuleContext context) => paths
        .Select(path => WebTexts.Parts(path, context).FirstOrDefault(static part => part.Constant is not "").Value)
        .Any(first => first is not null && OperandSyntax.AreSame(first, input));

    private static IEnumerable<ExpressionSyntax> PathsOf(SyntaxNode node, IMethodSymbol target) => Slots
        .Select(slot => CallArguments.Find(node, target, slot))
        .OfType<ExpressionSyntax>();

    private static bool MayOpen(SyntaxNode node) => node is InvocationExpressionSyntax { Expression: var callee }
        ? CallSyntax.NameOf(callee) is "PhysicalFile" || IsFileCall(callee)
        : Creations.Contains(CreatedTypes.NameOf(node));

    private static bool IsFileCall(ExpressionSyntax callee) =>
        CallSyntax.NameOf(callee) is not "Exists" && CallSyntax.ReceiverOf(callee) is { } owner && Owners.Contains(CallSyntax.NameOf(owner));

    private static ExpressionSyntax? SentPath(SyntaxNode node, IMethodSymbol target, RuleContext context) => PathsOf(node, target)
        .Select(path => InputOf(path, context))
        .FirstOrDefault(static input => input is not null);

    private static ExpressionSyntax? InputOf(ExpressionSyntax path, RuleContext context)
    {
        var joined = WebTexts.Choices(path, context).Any(static choice => choice.DescendantNodesAndSelf().OfType<ExpressionSyntax>().Any(WebTexts.IsPathJoin));

        return WebTexts.Values(path, context)
            .Where(value => WebInputs.IsFromRequest(value, context) && !(joined && WebInputs.IsUploadName(value, context)))
            .FirstOrDefault(value => !WebGuards.IsJudged(value, context));
    }
}

internal static class WebUploads
{
    public static ImmutableArray<CodeRule> Rules { get; } = [new(PolicyRule.WebSecurity, [SyntaxKind.InvocationExpression], Joined)];

    public static RuleHit HitFor(ExpressionSyntax name) => new(
        "puts " + RuleGuards.Shown(name) + ", which the caller chose, into a path, so .. can leave the folder",
        "use Path.GetRandomFileName(), or Path.GetFileName(" + RuleGuards.Shown(name) + ") if the name must stay");

    private static ImmutableArray<RuleHit> Joined(SyntaxNode node, RuleContext context)
    {
        if (node is not InvocationExpressionSyntax call || !WebTexts.IsPathJoin(call) || !ExceptionSyntax.Mentions(ValueShapes.MemberOf(call), "FileName"))
            return [];

        if (context.Model is null)
            return [CallSyntax.Candidate];

        return call.ArgumentList.Arguments
            .SelectMany(argument => WebTexts.Values(argument.Expression, context))
            .FirstOrDefault(value => WebInputs.IsUploadName(value, context) && !WebGuards.IsJudged(value, context)) is { } name
                ? [HitFor(name)]
                : [];
    }
}
