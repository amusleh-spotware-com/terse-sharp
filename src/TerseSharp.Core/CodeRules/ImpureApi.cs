using System.Collections.Frozen;

namespace TerseSharp.Core.CodeRules;

internal sealed record ImpureApi(string Effect, string Fix, string[] Members)
{
    private const string Any = "*";

    private static readonly ImpureApi[] Table =
    [
        new("touches files", "take the content as a parameter and let the caller read or write the file",
        [
            "System.IO.File.*", "System.IO.Directory.*", "System.IO.Path.Exists", "System.IO.Path.GetTempPath", "System.IO.Path.GetTempFileName",
            "System.IO.FileInfo.Open", "System.IO.FileInfo.OpenRead", "System.IO.FileInfo.OpenText", "System.IO.FileInfo.OpenWrite", "System.IO.FileInfo.Create", "System.IO.FileInfo.Delete",
            "System.IO.FileStream.new",
        ]),
        new("uses the network", "take the response as a parameter and let the caller send the request",
        [
            "System.Net.Dns.*", "System.Net.Http.HttpClient.new", "System.Net.Sockets.TcpClient.new", "System.Net.Sockets.UdpClient.new", "System.Net.Sockets.Socket.new",
            "System.Net.Http.HttpClient.Send", "System.Net.Http.HttpClient.SendAsync", "System.Net.Http.HttpClient.GetAsync", "System.Net.Http.HttpClient.GetStringAsync",
            "System.Net.Http.HttpClient.GetStreamAsync", "System.Net.Http.HttpClient.GetByteArrayAsync", "System.Net.Http.HttpClient.PostAsync", "System.Net.Http.HttpClient.PutAsync",
            "System.Net.Http.HttpClient.PatchAsync", "System.Net.Http.HttpClient.DeleteAsync",
        ]),
        new("uses the console", "return the text and let the caller print it", ["System.Console.*"]),
        new("reads the clock", "take the time as a parameter",
        [
            "System.DateTime.Now", "System.DateTime.UtcNow", "System.DateTime.Today", "System.DateTimeOffset.Now", "System.DateTimeOffset.UtcNow",
            "System.TimeProvider.GetUtcNow", "System.TimeProvider.GetLocalNow", "System.TimeProvider.GetTimestamp",
            "System.Diagnostics.Stopwatch.StartNew", "System.Diagnostics.Stopwatch.GetTimestamp", "System.Environment.TickCount", "System.Environment.TickCount64",
        ]),
        new("gives another value on every call", "take the value as a parameter",
        [
            "System.Random.new", "System.Random.Shared", "System.Guid.NewGuid", "System.Guid.CreateVersion7", "System.IO.Path.GetRandomFileName",
            "System.Security.Cryptography.RandomNumberGenerator.*",
        ]),
        new("depends on the machine", "take the setting as a parameter",
        [
            "System.Environment.GetEnvironmentVariable", "System.Environment.GetEnvironmentVariables", "System.Environment.SetEnvironmentVariable", "System.Environment.GetCommandLineArgs",
            "System.Environment.GetFolderPath", "System.Environment.CurrentDirectory", "System.Environment.MachineName", "System.Environment.UserName", "System.Environment.ProcessorCount",
            "System.Environment.Exit", "System.Environment.FailFast",
        ]),
        new("works with a process", "take its output as a parameter and let the caller run it", ["System.Diagnostics.Process.*"]),
    ];

    private static readonly FrozenDictionary<string, ImpureApi> Known = Table
        .SelectMany(static api => api.Members.Select(member => (Member: member, Api: api)))
        .ToFrozenDictionary(static entry => entry.Member, static entry => entry.Api, StringComparer.Ordinal);

    private static readonly FrozenSet<string> Names = Known.Keys.Select(Written).ToFrozenSet(StringComparer.Ordinal);

    public static bool MayBe(string receiver, string member) => Names.Contains(member) || Names.Contains(receiver + "." + Any);

    public static ImpureApi? Find(string type, string member) =>
        Known.TryGetValue(type + "." + member, out var exact) ? exact : Known.GetValueOrDefault(type + "." + Any);

    private static string Written(string member)
    {
        var last = member.LastIndexOf('.');

        return member.EndsWith(Any, StringComparison.Ordinal) ? member[(member.LastIndexOf('.', last - 1) + 1)..] : member[(last + 1)..];
    }
}
