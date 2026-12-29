namespace TerseSharp.Core.CodeRules;

internal static class SecretNames
{
    private static readonly string[] Passwords = ["password", "passwd", "pwd", "passphrase"];

    private static readonly string[] Secrets =
        ["secret", "apikey", "accesskey", "privatekey", "accesstoken", "authtoken", "apitoken", "sessiontoken", "refreshtoken", "resettoken", "bearertoken", "csrftoken"];

    private static readonly string[] Digests = ["hash", "encrypted", "encoded", "masked", "protected"];

    private static readonly string[] Revisions = ["confirm", "repeat", "retype", "verify", "again", "new", "old", "previous", "current", "original", "last"];

    private static readonly string[] Markers = ["concurrency", "correlation", "lock", "lease", "continuation", "cancel", "trace", "request", "idempotency", "subscription", "version", "sync"];

    private static readonly string[] Bytes = ["key", "salt", "nonce", "token", "secret"];

    public static bool IsPassword(string name) => Ends(name, Passwords) && !Holds(name, Digests);

    public static bool IsSecret(string name) => IsPassword(name) || (Ends(name, Secrets) && !Holds(name, Digests));

    public static bool IsRevision(string name) => Holds(name, Revisions);

    public static bool IsKeyBytes(string name) => Ends(name, Bytes) || name.Equals("iv", StringComparison.OrdinalIgnoreCase);

    public static bool IsIssued(string name, bool isText) => IsSeed(name) || (isText && IsToken(name));

    private static bool IsSeed(string name) => IsSecret(name) || name.EndsWith("salt", StringComparison.OrdinalIgnoreCase);

    private static bool IsToken(string name) => name.EndsWith("token", StringComparison.OrdinalIgnoreCase) && !Holds(name, Markers);

    private static bool Ends(string name, string[] words) => words.Any(word => name.EndsWith(word, StringComparison.OrdinalIgnoreCase));

    private static bool Holds(string name, string[] words) => words.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));
}
