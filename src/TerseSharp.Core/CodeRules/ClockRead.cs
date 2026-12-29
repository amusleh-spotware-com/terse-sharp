namespace TerseSharp.Core.CodeRules;

internal readonly record struct ClockRead(ClockKind Kind, string Other)
{
    public static ClockRead Named(string member) => member switch
    {
        nameof(DateTime.Now) => new(ClockKind.Local, nameof(DateTime.UtcNow)),
        nameof(DateTime.Today) => new(ClockKind.Local, "UtcNow.Date"),
        nameof(DateTimeOffset.LocalDateTime) => new(ClockKind.Local, nameof(DateTimeOffset.UtcDateTime)),
        nameof(DateTime.ToLocalTime) => new(ClockKind.Local, nameof(DateTime.ToUniversalTime)),
        nameof(DateTime.UtcNow) => new(ClockKind.Utc, nameof(DateTime.Now)),
        nameof(DateTimeOffset.UtcDateTime) => new(ClockKind.Utc, nameof(DateTimeOffset.LocalDateTime)),
        nameof(DateTime.ToUniversalTime) => new(ClockKind.Utc, nameof(DateTime.ToLocalTime)),
        _ => new(ClockKind.Unknown, ""),
    };
}
