using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class SecurityBasicsRuleTests
{
    private const string Trust = "return true only for SslPolicyErrors.None or for the thumbprint of the one certificate you trust";

    private const string Data = """
        using System;
        using System.Data;
        public sealed class Request { public string Id { get; set; } = ""; }
        public sealed class Note { public string CommandText { get; set; } = ""; }
        public enum Order { Up, Down }
        public sealed class SqlCommand(string cmdText) : IDbCommand
        {
            public string? CommandText { get; set; } = cmdText;
            public int CommandTimeout { get; set; }
            public CommandType CommandType { get; set; }
            public IDbConnection? Connection { get; set; }
            public IDataParameterCollection Parameters => throw new NotSupportedException();
            public IDbTransaction? Transaction { get; set; }
            public UpdateRowSource UpdatedRowSource { get; set; }
            public void Cancel() { }
            public IDbDataParameter CreateParameter() => throw new NotSupportedException();
            public void Dispose() { }
            public int ExecuteNonQuery() => 0;
            public IDataReader ExecuteReader() => throw new NotSupportedException();
            public IDataReader ExecuteReader(CommandBehavior behavior) => throw new NotSupportedException();
            public object? ExecuteScalar() => null;
            public void Prepare() { }
        }
        """;

    private const string Packages = """
        namespace Dapper
        {
            public static class SqlMapper { public static int Execute(this System.Data.IDbConnection connection, string sql, object? param = null) => 0; }
        }
        namespace Microsoft.EntityFrameworkCore
        {
            public sealed class DatabaseFacade { }
            public static class RelationalDatabaseFacadeExtensions
            {
                public static int ExecuteSqlRaw(this DatabaseFacade database, string sql, params object[] parameters) => 0;
                public static int ExecuteSql(this DatabaseFacade database, System.FormattableString sql) => 0;
            }
        }
        namespace System.DirectoryServices { public sealed class DirectorySearcher { public string Filter { get; set; } = ""; } }
        namespace MongoDB.Bson { public sealed class BsonDocument { public static BsonDocument Parse(string json) => new(); } }
        """;

    private static readonly CodeRuleProbe Probe = new(PolicyRule.SecurityBasics) { Others = [Data, Packages] };

    private static string Class(string member) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Data;
        using System.Data.Common;
        using System.Diagnostics;
        using System.DirectoryServices;
        using System.Linq;
        using System.Net.Http;
        using System.Net.Security;
        using System.Security.Cryptography.X509Certificates;
        using System.Xml;
        using Dapper;
        using Microsoft.EntityFrameworkCore;
        using MongoDB.Bson;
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
    [InlineData("""public void Run(DbCommand command, string name) { command.CommandText = "SELECT * FROM Users WHERE Name = '" + name + "'"; }""", "name", "write @name in its place, without quotes, and add the value to Parameters")]
    [InlineData("""public void Run(IDbCommand command, Request request) { var sql = $"DELETE FROM Users WHERE Id = {request.Id}"; command.CommandText = sql; }""", "request.Id", "write @id in its place, without quotes, and add the value to Parameters")]
    [InlineData("""public IDbCommand Run(string? name) => new SqlCommand("SELECT 1 WHERE Name = '" + name?.Trim() + "'");""", "name?.Trim()", "write @name in its place, without quotes, and add the value to Parameters")]
    [InlineData("""public void Run(IDbConnection connection, string name) { connection.Execute(string.Format("DELETE FROM Users WHERE Name = '{0}'", name)); }""", "name", "write @name in its place, without quotes, and pass new { name = name }")]
    [InlineData("""public void Run(DatabaseFacade database, string name) { database.ExecuteSqlRaw($"DELETE FROM Users WHERE Name = '{name}'"); }""", "name", "call ExecuteSql with one interpolated string and no quotes around name, which sends it as a parameter")]
    [InlineData("""public void Run(DbCommand command, string column) { command.CommandText = $"SELECT * FROM Users ORDER BY {column}"; }""", "column", "a table or column name cannot be a parameter: choose column in a switch over the allowed names")]
    [InlineData("""public void Run(DbCommand command, string[] names) { command.CommandText = $"SELECT * FROM Users WHERE Name IN ({string.Join(", ", names.Select(name => "'" + name + "'"))})"; }""", "name", "write @name in its place, without quotes, and add the value to Parameters")]
    [InlineData("""public void Run(DbCommand command, string name) => Find(command, name); private static void Find(DbCommand command, string wanted) { command.CommandText = "SELECT * FROM Users WHERE Name = '" + wanted + "'"; }""", "wanted", "write @wanted in its place, without quotes, and add the value to Parameters")]
    public void Findings_ForSqlTextWithAValueInIt_NamesTheValue(string member, string value, string fix) =>
        AssertFound(member, "joins " + value + " into SQL text", fix);

    [Theory]
    [InlineData("""public void Run(DbCommand command, int id, Order order, Guid key) { command.CommandText = $"SELECT {id}, {order}, '{key}'"; }""")]
    [InlineData("""public void Run(DbCommand command, int[] ids) { var names = string.Join(", ", ids.Select((_, index) => "@p" + index)); command.CommandText = $"SELECT * FROM Users WHERE Id IN ({names})"; }""")]
    [InlineData("""private const string Table = "Users"; public void Run(DbCommand command) { command.CommandText = $"SELECT * FROM {Table}"; }""")]
    [InlineData("""private static readonly string Table = "Users"; private readonly string _schema = "dbo"; public void Run(DbCommand command) { command.CommandText = $"SELECT * FROM {_schema}.{Table}"; }""")]
    [InlineData("""public sealed class Store(string table) { public void Run(DbCommand command) { command.CommandText = $"SELECT * FROM {table}"; } }""")]
    [InlineData("""private static readonly HashSet<string> Allowed = ["Id", "Name"]; public void Run(DbCommand command, string column) { if (!Allowed.Contains(column)) return; command.CommandText = $"SELECT * FROM Users ORDER BY {column}"; }""")]
    [InlineData("""public void Run(DbCommand command, string order) { if (order is not ("ASC" or "DESC")) return; command.CommandText = $"SELECT * FROM Users ORDER BY Id {order}"; }""")]
    [InlineData("""public void Run(DbCommand command, string sql) { command.CommandText = sql + " LIMIT 1"; }""")]
    [InlineData("""public void Run(DbCommand command, string text) { command.CommandText = text; }""")]
    [InlineData("""public void Run(DbCommand command, string? text) { command.CommandText = text ?? "SELECT 1"; }""")]
    [InlineData("""public void Run(DbCommand command, bool down) { command.CommandText = $"SELECT * FROM Users ORDER BY Id {(down ? "DESC" : "ASC")}"; }""")]
    [InlineData("""public void Run(DbCommand command, Request options) { command.CommandText = $"SELECT * FROM [{options.Id}].Users"; }""")]
    [InlineData("""public void Run(DatabaseFacade database, string name) { database.ExecuteSql($"DELETE FROM Users WHERE Name = {name}"); database.ExecuteSqlRaw("DELETE FROM Users WHERE Name = {0}", name); }""")]
    [InlineData("""public void Run(Note note, string name) { note.CommandText = "for " + name; }""")]
    [InlineData("""public void Run(DbCommand command) { Count("Users", "Name"); Count("Users", "Id"); void Count(string table, string column) { command.CommandText = $"SELECT COUNT(1) FROM info('{table}') WHERE name = '{column}'"; } }""")]
    [InlineData("""public void Run(DbCommand command) => Find(command, "admin"); private static void Find(DbCommand command, string wanted) { command.CommandText = "SELECT * FROM Users WHERE Name = '" + wanted + "'"; }""")]
    public void Findings_ForSqlTextNobodyCanChange_StaysSilent(string member) => AssertSilent(member);

    [Fact]
    public void Findings_ForSqlTextBuiltFromItself_End() =>
        Assert.Empty(Probe.Measured(Class("public void Run(DbCommand command) { string sql = sql + sql + sql; command.CommandText = sql; }")));

    [Theory]
    [InlineData("""public XmlNode? Run(XmlDocument document, string name) => document.SelectSingleNode("//user[@name='" + name + "']");""", "joins name into an XPath expression", "keep the path constant and compare name with the value of each node in C#")]
    [InlineData("""public void Run(DirectorySearcher searcher, string name) { searcher.Filter = $"(&(objectClass=user)(cn={name}))"; }""", "joins name into an LDAP filter", @"escape name first: \ * ( ) and NUL become \5c \2a \28 \29 \00")]
    [InlineData("""public BsonDocument Run(string name) => BsonDocument.Parse("{ name: '" + name + "' }");""", "joins name into BSON text", "build the document from values with new BsonDocument(name, value), so name stays a value")]
    public void Findings_ForAQueryLanguageWithAValueInIt_NamesTheLanguage(string member, string measured, string fix) =>
        AssertFound(member, measured, fix);

    [Theory]
    [InlineData("""public XmlNode? Run(XmlDocument document, int index) => document.SelectSingleNode("//user[" + index + "]");""")]
    [InlineData("""public BsonDocument Run(string json) => BsonDocument.Parse(json);""")]
    [InlineData("""public int Run(string text) => int.Parse("1" + text);""")]
    public void Findings_ForAQueryLanguageWithoutOutsideText_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("""public void Run(string command) { Process.Start("cmd.exe", "/c " + command); }""", "command", "cmd")]
    [InlineData("""public ProcessStartInfo Run(string path) => new ProcessStartInfo { FileName = "/bin/sh", ArgumentList = { "-c", $"ls {path}" } };""", "path", "sh")]
    [InlineData("""public ProcessStartInfo Run(string path) => new ProcessStartInfo("powershell", $"Get-Item {path}");""", "path", "powershell")]
    [InlineData("""public void Run(string path) { var start = new ProcessStartInfo("bash"); start.Arguments = $"-c \"ls {path}\""; }""", "path", "bash")]
    public void Findings_ForAShellCommandWithAValueInIt_NamesTheShell(string member, string value, string shell) =>
        AssertFound(member, "joins " + value + " into a command that " + shell + " runs", "start the program itself and pass " + value + " through ArgumentList, so that no shell reads it");

    [Fact]
    public void Findings_ForJoinedArguments_AskForTheList() =>
        AssertFound("""public ProcessStartInfo Run(string path) => new ProcessStartInfo("git", $"clone {path}");""", "joins path into one Arguments string", "add each argument to ArgumentList, which quotes path");

    [Theory]
    [InlineData("""public void Run(int count) { Process.Start("git", $"log -n {count}"); }""")]
    [InlineData("""public void Run(string arguments) { Process.Start("git", arguments + " --quiet"); }""")]
    [InlineData("""public void Run(string path) { Process.Start("explorer.exe", "/select," + path); }""")]
    [InlineData("""public ProcessStartInfo Run(string path) => new ProcessStartInfo("sh", ["-c", "ls \"$1\"", "_", path]);""")]
    [InlineData("""public ProcessStartInfo Run(string path) => new ProcessStartInfo("git") { ArgumentList = { "clone", path } };""")]
    [InlineData("""public void Run(string inputArg) { Process.Start("ffmpeg", $"-loglevel error {inputArg} -an"); }""")]
    [InlineData("""public void Run(string path) => Play(Quoted(path)); private static string Quoted(string path) => "\"" + path + "\""; private static void Play(string input) { Process.Start("ffmpeg", $"-i {input} -an"); }""")]
    public void Findings_ForArgumentsThatStayApart_StaysSilent(string member) => AssertSilent(member);

    [Theory]
    [InlineData("public HttpClientHandler Run() => new HttpClientHandler { ServerCertificateCustomValidationCallback = (message, certificate, chain, errors) => true };", "the certificate callback always returns true", Trust)]
    [InlineData("public SslClientAuthenticationOptions Run() => new SslClientAuthenticationOptions { RemoteCertificateValidationCallback = delegate { return true; } };", "the certificate callback always returns true", Trust)]
    [InlineData("public static bool Accept(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors) { Console.WriteLine(errors); return true; }", "Accept accepts every certificate", Trust)]
    [InlineData("public HttpClientHandler Run() => new HttpClientHandler { ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator };", "DangerousAcceptAnyServerCertificateValidator accepts every certificate", "remove it, or " + Trust)]
    public void Findings_ForACertificateCheckThatAcceptsAll_AskForARealOne(string member, string measured, string fix) =>
        AssertFound(member, measured, fix);

    [Theory]
    [InlineData("public HttpClientHandler Run() => new HttpClientHandler { ServerCertificateCustomValidationCallback = (message, certificate, chain, errors) => errors == SslPolicyErrors.None };")]
    [InlineData("public static bool Accept(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors) { if (errors != SslPolicyErrors.None) throw new InvalidOperationException(); return true; }")]
    [InlineData("public static Func<int, int, int, int, bool> Run() => (first, second, third, fourth) => true;")]
    [InlineData("public static bool Accept(int first, int second, int third, int fourth) => true;")]
    [InlineData("public static string Run() => nameof(HttpClientHandler.DangerousAcceptAnyServerCertificateValidator);")]
    public void Findings_ForACallbackThatChecks_StaysSilent(string member) => AssertSilent(member);

    [Fact]
    public void Findings_AtReject_KeepTheAdvisoryShapesAtWarn()
    {
        var strict = Probe with { Policy = """{"policy":{"rules":{"securityBasics":{"action":"reject"}}}}""" };
        var sites = Class("""public void Run(string path) { Process.Start("cmd.exe", "/c " + path); Process.Start("git", "clone " + path); }""");

        Assert.Equal([PolicyAction.Reject, PolicyAction.Warn], strict.Findings(sites).Select(static finding => finding.Action));
    }

    [Fact]
    public void Judge_InATestProject_LeavesTheShapesAlone()
    {
        using var workspace = new AdhocWorkspace();
        var tests = workspace.AddProject("Sample.Tests", LanguageNames.CSharp).AddMetadataReference(MetadataReference.CreateFromFile(typeof(FactAttribute).Assembly.Location));
        var literal = CSharpSyntaxTree.ParseText("""class C { string text = "Server=db1;Password=hunter2!"; }""", cancellationToken: TestContext.Current.CancellationToken).GetRoot(TestContext.Current.CancellationToken).DescendantNodes().OfType<LiteralExpressionSyntax>().Single();
        var context = new RuleContext(PolicySettings.Parse("""{"policy":{}}"""), null);
        var rule = SecurityBasicsRule.Rules.Single(static rule => rule.Syntactic);

        Assert.Single(rule.Judge(literal, context));
        Assert.Empty(rule.Judge(literal, context with { Project = tests }));
    }
}
