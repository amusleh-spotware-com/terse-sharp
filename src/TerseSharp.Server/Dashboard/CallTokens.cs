namespace TerseSharp.Server.Dashboard;

internal static class CallTokens
{
    private const int CharactersPerToken = 4;

    public static long Input(CallEvent call) => call.InputTokens ?? Rough(call.InputCharacters);

    public static long Output(CallEvent call) => call.OutputTokens ?? Rough(call.OutputCharacters);

    public static long? Baseline(CallEvent call) => call.BaselineTokens ?? (call.BaselineCharacters is { } characters ? Rough(characters) : null);

    public static long? Saved(CallEvent call) => Baseline(call) - Output(call);

    private static long Rough(long characters) => (characters + CharactersPerToken - 1) / CharactersPerToken;
}
