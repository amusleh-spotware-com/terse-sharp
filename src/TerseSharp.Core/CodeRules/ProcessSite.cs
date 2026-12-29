using System.Collections.Frozen;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal sealed record ProcessSite(string Program, ExpressionSyntax? Text, ImmutableArray<ExpressionSyntax> Items)
{
    private const string FileName = "FileName";

    public static ProcessSite Created(BaseObjectCreationExpressionSyntax creation, RuleContext context)
    {
        var given = context.SymbolOf(creation) is IMethodSymbol target ? CallArguments.Find(creation, target, "arguments") : null;
        var text = CallArguments.Initial(creation, "Arguments") ?? given;

        return new(ProgramOf(creation, context), text, CallArguments.Listed(CallArguments.Initial(creation, "ArgumentList") ?? given));
    }

    public static ProcessSite Started(InvocationExpressionSyntax start, IMethodSymbol target, RuleContext context)
    {
        var given = CallArguments.Find(start, target, "arguments");

        return new(ShortName(CallArguments.Find(start, target, "fileName"), context), given, CallArguments.Listed(given));
    }

    public static ProcessSite Assigned(AssignmentExpressionSyntax assignment, ExpressionSyntax receiver, RuleContext context) =>
        new(ProgramOf(receiver, context), assignment.Right, []);

    private static string ProgramOf(ExpressionSyntax receiver, RuleContext context)
    {
        var named = ValueShapes.MemberOf(receiver).DescendantNodes().OfType<AssignmentExpressionSyntax>().FirstOrDefault(assignment => Names(assignment, receiver));

        if (named is not null)
            return ShortName(named.Right, context);

        return receiver is IdentifierNameSyntax local && LocalOrigins.DeclaredOnce(local)?.Initializer?.Value is BaseObjectCreationExpressionSyntax creation
            ? ProgramOf(creation, context)
            : "";
    }

    private static string ProgramOf(BaseObjectCreationExpressionSyntax creation, RuleContext context)
    {
        var given = context.SymbolOf(creation) is IMethodSymbol target ? CallArguments.Find(creation, target, "fileName") : null;

        return ShortName(CallArguments.Initial(creation, FileName) ?? given, context);
    }

    private static bool Names(AssignmentExpressionSyntax assignment, ExpressionSyntax receiver) =>
        assignment.Left is MemberAccessExpressionSyntax { Name.Identifier.ValueText: FileName } access && OperandSyntax.AreSame(access.Expression, receiver);

    private static string ShortName(ExpressionSyntax? file, RuleContext context)
    {
        if (file is null || context.ConstantOf(file).Value is not string path)
            return "";

        var name = path.AsSpan(path.AsSpan().LastIndexOfAny('/', '\\') + 1);

        return (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name).ToString();
    }
}

internal static class ShellCode
{
    private const StringComparison Loose = StringComparison.OrdinalIgnoreCase;

    private static readonly FrozenSet<string> PowerShells = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "powershell", "pwsh");

    private static readonly FrozenSet<string> Posix = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "sh", "bash", "zsh", "dash", "ksh");

    private static readonly FrozenSet<string> Switches = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "-c", "-lc", "/c", "/k", "-Command");

    public static JoinedText? JoinedIn(ProcessSite site, RuleContext context) =>
        IsShell(site.Program) && CodeOf(site, context) is { } code ? BuiltText.Outside(code, context).FirstOrDefault() : null;

    private static ExpressionSyntax? CodeOf(ProcessSite site, RuleContext context)
    {
        if (!site.Items.IsEmpty)
            return site.Items.Zip(site.Items.Skip(1)).FirstOrDefault(pair => context.ConstantOf(pair.First).Value is string option && Switches.Contains(option)).Second;

        return site.Text is { } text && RunsCode(site.Program, BuiltText.Constants(text, context)) ? text : null;
    }

    private static bool IsShell(string program) =>
        program.Equals("cmd", Loose) || PowerShells.Contains(program) || Posix.Contains(program);

    private static bool RunsCode(string program, string constants) => program switch
    {
        _ when PowerShells.Contains(program) => !constants.Contains("-File", Loose) && !constants.Contains("-Enc", Loose),
        _ when Posix.Contains(program) => constants.Contains("-c ", Loose) || constants.Contains("-lc ", Loose),
        _ => constants.Contains("/c", Loose) || constants.Contains("/k", Loose),
    };
}
