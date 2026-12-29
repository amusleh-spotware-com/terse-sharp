using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TerseSharp.Core.CodeRules;

internal static class UiCommands
{
    public static IEnumerable<RuleHit> Untold(UiObservable source, RuleContext context) => source.Type.Members
        .OfType<MethodDeclarationSyntax>()
        .Where(method => GuardOf(method) is { } guard && DependsOn(guard, source, context))
        .Select(static method => CommandOf(method.Identifier.ValueText))
        .Where(command => !UiRaises.TellsCommand(source, command))
        .Select(command => new RuleHit(command + " is not told when " + source.Generated + " changes, its CanExecute reads it", "add [NotifyCanExecuteChangedFor(nameof(" + command + "))] to " + source.Declared) { Advisory = true });

    public static bool IsGuard(TypeDeclarationSyntax type, string name) => type.Members
        .OfType<MethodDeclarationSyntax>()
        .Any(method => GuardOf(method) is { } guard && guard.Equals(name, StringComparison.Ordinal));

    private static string? GuardOf(MethodDeclarationSyntax method) => UiMarks.Find(method, "RelayCommand")?.ArgumentList?.Arguments
        .FirstOrDefault(static argument => argument.NameEquals?.Name.Identifier.ValueText is "CanExecute")?.Expression switch
    {
        InvocationExpressionSyntax { ArgumentList.Arguments: [{ Expression: var named }] } => CallSyntax.NameOf(named),
        LiteralExpressionSyntax text => text.Token.ValueText,
        _ => null,
    };

    private static bool DependsOn(string guard, UiObservable source, RuleContext context) =>
        guard.Equals(source.Generated, StringComparison.Ordinal) || source.Type.Members.Any(member => IsNamed(member, guard) && UiDependants.Reads(member, source, context));

    private static bool IsNamed(MemberDeclarationSyntax member, string name) => member switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText.Equals(name, StringComparison.Ordinal),
        PropertyDeclarationSyntax property => property.Identifier.ValueText.Equals(name, StringComparison.Ordinal),
        _ => false,
    };

    private static string CommandOf(string method)
    {
        var bare = method is ['O', 'n', >= 'A' and <= 'Z', ..] ? method.AsSpan(2) : method;

        return string.Concat(bare.EndsWith("Async", StringComparison.Ordinal) ? bare[..^"Async".Length] : bare, "Command");
    }
}
