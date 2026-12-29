using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class SecurityBasicsSecretTests
{
    private const string LoadKey = "load the key at run time from configuration or a secret store";

    private const string Store = "read it at run time from configuration, a secret store or an environment variable";

    private const string FixedTime = "compare the UTF-8 bytes of both with CryptographicOperations.FixedTimeEquals, after a null check";

    private const string Packages = """
        public sealed class Settings { public string ApiKey { get; set; } = ""; public string Password { get; set; } = ""; }
        namespace Microsoft.IdentityModel.Tokens { public sealed class SymmetricSecurityKey(byte[] key) { public int Size => key.Length; } }
        namespace Newtonsoft.Json
        {
            public enum TypeNameHandling { None, Objects, Arrays, All, Auto }
            public sealed class JsonSerializerSettings { public TypeNameHandling TypeNameHandling { get; set; } public object? SerializationBinder { get; set; } }
        }
        namespace MessagePack
        {
            public static class MessagePackSerializer { public static class Typeless { public static object? Deserialize(byte[] data) => null; } }
        }
        """;

    private static readonly CodeRuleProbe Probe = new(PolicyRule.SecurityBasics) { Others = [Packages] };

    private static string Class(string member) => $$"""
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.IO.Compression;
        using System.IO.Pipes;
        using System.Linq;
        using System.Linq.Expressions;
        using System.Security.Cryptography;
        using System.Text;
        using System.Text.RegularExpressions;
        using System.Xml;
        using MessagePack;
        using Microsoft.IdentityModel.Tokens;
        using Newtonsoft.Json;
        public class Sample
        {
            {{member}}
        }
        """;

    private static void AssertFound(string member, string measured, string fix)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Equal([(measured, fix)], Probe.Findings(Class(member)).Select(static finding => (finding.Measured, finding.Fix ?? "")));
    }

    private static void AssertSilent(string member)
    {
        Assert.Empty(Probe.Errors(Class(member)));
        Assert.Empty(Probe.Measured(Class(member)));
    }

    [Theory]
    [InlineData("""public HMACSHA256 Run() => new HMACSHA256(Encoding.UTF8.GetBytes("k1"));""", "HMACSHA256 gets a constant key", LoadKey)]
    [InlineData("""private static readonly byte[] Key = { 1, 2, 3 }; public AesGcm Run() => new AesGcm(Key, 16);""", "AesGcm gets a constant key", LoadKey)]
    [InlineData("""public SymmetricSecurityKey Run() { var key = Convert.FromBase64String("AAEC"); return new SymmetricSecurityKey(key); }""", "SymmetricSecurityKey gets a constant key", LoadKey)]
    [InlineData("public void Run(Aes aes) { aes.IV = new byte[16]; }", "SymmetricAlgorithm gets a constant IV", "call GenerateIV() for every message and store the IV beside the data")]
    [InlineData("public void Run(AesGcm aes, byte[] data, byte[] cipher, byte[] tag) { aes.Encrypt(new byte[12], data, cipher, tag); }", "AesGcm gets a constant nonce", "fill a new nonce for every message with RandomNumberGenerator.Fill and store it beside the data")]
    public void Findings_ForAConstantKeyOrNonce_NamesItsUser(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("public HMACSHA256 Run(byte[] key) => new HMACSHA256(key);")]
    [InlineData("public HMACSHA256 Run() => new HMACSHA256(RandomNumberGenerator.GetBytes(32));")]
    [InlineData("public HMACSHA256 Run() => new HMACSHA256(new byte[32]);")]
    [InlineData("public void Run(AesGcm aes, byte[] data, byte[] cipher, byte[] tag) { var nonce = new byte[12]; RandomNumberGenerator.Fill(nonce); aes.Encrypt(nonce, data, cipher, tag); }")]
    [InlineData("public ICryptoTransform Run(Aes aes) { aes.IV = new byte[16]; return aes.CreateDecryptor(); }")]
    [InlineData("""public byte[] Run(string botToken) => HMACSHA256.HashData("WebAppData"u8, Encoding.UTF8.GetBytes(botToken));""")]
    public void Findings_ForAKeyMadeAtRunTime_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public byte[] Run(string password, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(password, salt, 10000, HashAlgorithmName.SHA256, 32);", "PBKDF2 runs 10000 iterations, below 100000", "use 600000 with SHA-256 and store the count beside the hash, so that old hashes still verify")]
    [InlineData("public byte[] Run(string password) => SHA256.HashData(Encoding.UTF8.GetBytes(password));", "password goes through one fast hash", "derive it with a random salt and 600000 iterations of Rfc2898DeriveBytes.Pbkdf2")]
    [InlineData("public byte[] Run(SHA512 hash, string userPassword, string salt) { var bytes = Encoding.UTF8.GetBytes(salt + userPassword); return hash.ComputeHash(bytes); }", "userPassword goes through one fast hash", "derive it with a random salt and 600000 iterations of Rfc2898DeriveBytes.Pbkdf2")]
    public void Findings_ForAPasswordHashedTooFast_AskForMoreWork(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("public byte[] Run(string password, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(password, salt, 600000, HashAlgorithmName.SHA256, 32);")]
    [InlineData("public byte[] Run(byte[] block, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(block, salt, 1, HashAlgorithmName.SHA256, 32);")]
    [InlineData("public byte[] Run(string password, byte[] salt, int rounds) => Rfc2898DeriveBytes.Pbkdf2(password, salt, rounds, HashAlgorithmName.SHA256, 32);")]
    [InlineData("public byte[] Run(string password, byte[] salt) => Rfc2898DeriveBytes.Pbkdf2(SHA512.HashData(Encoding.UTF8.GetBytes(password)), salt, 600000, HashAlgorithmName.SHA256, 32);")]
    [InlineData("public byte[] Run(string password) => SHA1.HashData(Encoding.UTF8.GetBytes(password));")]
    [InlineData("public byte[] Run(string fileName) => SHA256.HashData(Encoding.UTF8.GetBytes(fileName));")]
    public void Findings_ForAHashThatIsSlowOrNotForAPassword_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public JsonSerializerSettings Run() => new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.All };", "TypeNameHandling.All lets the JSON choose the type to create", "keep TypeNameHandling.None, or set a SerializationBinder that allows only the types you expect")]
    [InlineData("public object? Run(byte[] data) => MessagePackSerializer.Typeless.Deserialize(data);", "MessagePackSerializer.Typeless lets the data choose the type to create", "call MessagePackSerializer.Deserialize<T> with the type you expect")]
    [InlineData("public void Run(ZipArchive archive, string root) { foreach (var entry in archive.Entries) entry.ExtractToFile(Path.Combine(root, entry.FullName)); }", "writes to a path made from entry.FullName without a check that it stays inside root", "take Path.GetFullPath of the result and refuse it unless it starts with the full path of root and a separator")]
    [InlineData("public XmlReaderSettings Run() => new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new XmlUrlResolver() };", "XmlReaderSettings reads a DTD and opens the files and addresses it names", "set XmlResolver = null, or DtdProcessing = DtdProcessing.Prohibit where the document needs no DTD")]
    [InlineData("public void Run(XmlDocument document) { document.XmlResolver = new XmlUrlResolver(); }", "XmlDocument reads a DTD and opens the files and addresses it names", "set XmlResolver = null, or DtdProcessing = DtdProcessing.Prohibit where the document needs no DTD")]
    public void Findings_ForInputThatChoosesTypesOrFiles_NamesTheChoice(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("public JsonSerializerSettings Run() => new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.None };")]
    [InlineData("public JsonSerializerSettings Run(object binder) => new JsonSerializerSettings { TypeNameHandling = TypeNameHandling.Auto, SerializationBinder = binder };")]
    [InlineData("public bool Run(JsonSerializerSettings settings) => settings.TypeNameHandling == TypeNameHandling.All;")]
    [InlineData("public void Run(ZipArchive archive, string root) { foreach (var entry in archive.Entries) { var path = Path.GetFullPath(Path.Combine(root, entry.FullName)); if (path.StartsWith(root, StringComparison.Ordinal)) entry.ExtractToFile(path); } }")]
    [InlineData("public void Run(ZipArchive archive, string root) { foreach (var entry in archive.Entries) entry.ExtractToFile(Path.Combine(root, entry.Name)); }")]
    [InlineData("public string Run(ZipArchiveEntry entry) => Path.Combine(\"virtual\", entry.FullName);")]
    [InlineData("public XmlReaderSettings Run() => new XmlReaderSettings { XmlResolver = new XmlUrlResolver() };")]
    [InlineData("public XmlReaderSettings Run() => new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null };")]
    public void Findings_ForInputThatIsHeldBack_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public void Run(int size) { Span<byte> buffer = stackalloc byte[size]; buffer.Clear(); }", "size", "size <= 256 ? stackalloc byte[size] : new byte[size]")]
    [InlineData("public void Run(string text) { Span<char> buffer = stackalloc char[text.Length]; for (var index = 0; index < text.Length; index++) buffer[index] = text[index]; }", "text.Length", "text.Length <= 256 ? stackalloc char[text.Length] : new char[text.Length]")]
    [InlineData("public unsafe void Run(int size) { byte* buffer = stackalloc byte[size]; buffer[0] = 1; }", "size", "throw when size is above a fixed limit before you allocate")]
    public void Findings_ForAStackBufferNobodyLimits_AskForTheLimit(string member, string size, string fix) =>
        AssertFound(member, "stackalloc takes " + size + " elements and nothing limits it", fix);

    [Theory]
    [InlineData("public void Run(int size) { if (size > 256) return; Span<byte> buffer = stackalloc byte[size]; buffer.Clear(); }")]
    [InlineData("public void Run(int size) { Span<byte> buffer = size <= 256 ? stackalloc byte[size] : new byte[size]; buffer.Clear(); }")]
    [InlineData("public void Run(int size) { Span<byte> buffer = stackalloc byte[Math.Min(size, 64)]; buffer.Clear(); }")]
    [InlineData("public void Run(byte size) { Span<byte> buffer = stackalloc byte[size]; buffer.Clear(); }")]
    [InlineData("private void Run(int size) { Span<byte> buffer = stackalloc byte[size]; buffer.Clear(); }")]
    [InlineData("private const int Size = 64; public void Run() { Span<byte> buffer = stackalloc byte[Size]; buffer.Clear(); }")]
    public void Findings_ForAStackBufferWithALimit_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public bool Run(string provided, Settings settings) => provided == settings.ApiKey;", "compares ApiKey with ==, which stops at the first different character", FixedTime)]
    [InlineData("public bool Run(HMACSHA256 hmac, byte[] body, string header) { var hash = hmac.ComputeHash(body); return Convert.ToHexString(hash) != header; }", "compares an HMAC with !=, which stops at the first different character", FixedTime)]
    [InlineData("public bool Run(byte[] key, byte[] body, byte[] signature) => HMACSHA256.HashData(key, body).AsSpan().SequenceEqual(signature);", "compares an HMAC with SequenceEqual, which stops at the first different byte", "call CryptographicOperations.FixedTimeEquals with the same two values")]
    public void Findings_ForASecretComparedEarlyOut_AskForFixedTime(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("public bool Run(string password, string confirmPassword) => password == confirmPassword;")]
    [InlineData("public bool Run(Settings left, Settings right) => left.ApiKey != right.ApiKey;")]
    [InlineData("""private string _password = ""; public string Entry { get => _password; set { if (_password != value) _password = value; } }""")]
    [InlineData("public bool Run(string? apiKey) => apiKey == null;")]
    [InlineData("public Expression<Func<Settings, bool>> Run(string provided) => settings => settings.ApiKey == provided;")]
    [InlineData("public bool Run(byte[] body, string header) => Convert.ToHexString(SHA256.HashData(body)) == header;")]
    public void Findings_ForAComparisonThatGuardsNothing_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("""public string Run() { var token = Guid.NewGuid().ToString("N"); return token; }""", "Guid.NewGuid() makes token, and a GUID is unique but not secret", "take it from RandomNumberGenerator.GetHexString(32)")]
    [InlineData("public string Run(Random random, string letters) { var password = new string(Enumerable.Repeat(letters, 12).Select(set => set[random.Next(set.Length)]).ToArray()); return password; }", "System.Random makes password, and its numbers can be predicted", "take it from RandomNumberGenerator.GetHexString(32)")]
    [InlineData("public void Run(Random random, byte[] salt) { random.NextBytes(salt); }", "System.Random fills salt, and its numbers can be predicted", "call RandomNumberGenerator.Fill(salt)")]
    public void Findings_ForASecretFromAWeakSource_NamesTheSource(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("public Guid Run() { var token = Guid.NewGuid(); return token; }")]
    [InlineData("public string Run() { var concurrencyToken = Guid.NewGuid().ToString(); return concurrencyToken; }")]
    [InlineData("public string Run() { var key = Guid.NewGuid().ToString(); return key; }")]
    [InlineData("public string Run() { var token = Sign(Guid.NewGuid()); return token; } private static string Sign(Guid id) => id.ToString();")]
    [InlineData("public string Run(Random random, string[] tokens) { var token = tokens[random.Next(tokens.Length)]; return token; }")]
    [InlineData("public void Run(Random random, byte[] picture) { random.NextBytes(picture); }")]
    public void Findings_ForARandomValueThatIsNoSecret_StaysSilent(string member) => AssertSilent(member);

    [Fact]
    public void Findings_ForAPasswordInAConstant_NeverRepeatIt()
    {
        var source = Class("""private const string Link = "Server=db1;Password=hunter2!;TrustServerCertificate=True"; private const string DbPassword = "hunter2!"; public string Run() => Link + DbPassword;""");
        var findings = Probe.Findings(source);

        Assert.Empty(Probe.Errors(source));
        Assert.Equal(
            [
                ("a constant connection string holds a password", Store),
                ("a constant connection string sets TrustServerCertificate=True", "remove it and install a certificate the client can verify"),
                ("DbPassword is a constant", Store),
            ],
            findings.Select(static finding => (finding.Measured, finding.Fix ?? "")));
        Assert.DoesNotContain(findings, static finding => (finding.Measured + finding.Fix).Contains("hunter2", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""private const string Link = "Server=db1;Password={0}"; public string Run() => Link;""")]
    [InlineData("""private const string Link = "Server=db1;Password="; public string Run() => Link;""")]
    [InlineData("""private const string Link = "Server=localhost;TrustServerCertificate=True"; public string Run() => Link;""")]
    [InlineData("""private const string Password = "Login:Entry"; public string Run() => Password;""")]
    [InlineData("""private const string ForgotPassword = "/forgot/1"; public string Run() => ForgotPassword;""")]
    [InlineData("""private const string Password = "Type 8 letters"; public string Run() => Password;""")]
    public void Findings_ForAConstantThatHoldsNoPassword_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("""public NamedPipeServerStream Run() => new NamedPipeServerStream("orders");""", "any account on the machine can open this pipe", "use the constructor that takes options and pass PipeOptions.CurrentUserOnly")]
    [InlineData("""public NamedPipeServerStream Run() => new NamedPipeServerStream("orders", PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);""", "any account on the machine can open this pipe", "pass PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly")]
    [InlineData("public bool Run(string text, string pattern) => Regex.IsMatch(text, pattern);", "runs a pattern from pattern with no time limit", "add RegexOptions.None and TimeSpan.FromSeconds(1) as the last arguments and catch RegexMatchTimeoutException, or use RegexOptions.NonBacktracking if the pattern has no lookaround or backreference")]
    [InlineData("public bool Run(string text, string wanted) => Has(text, wanted); private static bool Has(string text, string pattern) => Regex.IsMatch(text, pattern);", "runs a pattern from pattern with no time limit", "add RegexOptions.None and TimeSpan.FromSeconds(1) as the last arguments and catch RegexMatchTimeoutException, or use RegexOptions.NonBacktracking if the pattern has no lookaround or backreference")]
    [InlineData("""public Regex Run(string prefix) => new Regex("^" + prefix, RegexOptions.IgnoreCase);""", "runs a pattern from prefix with no time limit", "add TimeSpan.FromSeconds(1) as the last argument and catch RegexMatchTimeoutException, or use RegexOptions.NonBacktracking if the pattern has no lookaround or backreference")]
    public void Findings_ForAPipeOrPatternLeftOpen_NamesTheLimit(string member, string measured, string fix) => AssertFound(member, measured, fix);

    [Theory]
    [InlineData("""public NamedPipeServerStream Run() => new NamedPipeServerStream("orders", PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);""")]
    [InlineData("""public NamedPipeServerStream Run(PipeOptions options) => new NamedPipeServerStream("orders", PipeDirection.In, 1, PipeTransmissionMode.Byte, options);""")]
    [InlineData("""public bool Run(string text) => Regex.IsMatch(text, "^a+$");""")]
    [InlineData("""public Regex Run(string prefix) => new Regex("^" + Regex.Escape(prefix));""")]
    [InlineData("public Regex Run(string pattern) => new Regex(pattern, RegexOptions.None, TimeSpan.FromSeconds(1));")]
    [InlineData("public Regex Run(string pattern) => new Regex(pattern, RegexOptions.NonBacktracking);")]
    [InlineData("public sealed class Rules { public string[] Patterns { get; set; } = []; } private readonly Rules _rules = new(); public bool Run(string text) { foreach (var pattern in _rules.Patterns) { if (Regex.IsMatch(text, pattern)) return true; } return false; }")]
    [InlineData("public sealed class Rules { public string[] Patterns { get; set; } = []; } private readonly Rules _rules = new(); public Regex[] Run() => _rules.Patterns.Select(pattern => new Regex(pattern)).ToArray();")]
    [InlineData("""public int Run(string text) => Regex.Match(text, "^[a-z]+") is { Success: true } found ? Count(text, found.Value) : 0; private static int Count(string text, string name) => Regex.Count(text, "@" + name);""")]
    public void Findings_ForAPipeOrPatternWithALimit_StaysSilent(string member) => AssertSilent(member);
}
