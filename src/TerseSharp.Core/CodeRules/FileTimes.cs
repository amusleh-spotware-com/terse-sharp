using Microsoft.CodeAnalysis;

namespace TerseSharp.Core.CodeRules;

internal static class FileTimes
{
    public static ClockKind KindOf(ISymbol? member)
    {
        if (member?.ContainingType is not { } owner || RuleGuards.FullName(owner) is not ("System.IO.FileSystemInfo" or "System.IO.File" or "System.IO.Directory"))
            return ClockKind.Unknown;

        return member.Name.EndsWith("TimeUtc", StringComparison.Ordinal) ? ClockKind.Utc : ClockKind.Local;
    }
}
