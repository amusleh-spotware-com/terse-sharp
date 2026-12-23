namespace TerseSharp.Server;

public static partial class ToolGuard
{
    private static bool Unbound(string segment) => Array.Exists(Unflagged(Command(segment)), IsBare);

    private static bool IsBare(string operand) =>
        IsUnassigned(operand.StartsWith("${", StringComparison.Ordinal) && !operand.EndsWith('}') ? operand + "}" : operand);
}
