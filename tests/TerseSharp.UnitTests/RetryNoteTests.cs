using System.Reflection;
using System.Text.RegularExpressions;
using ModelContextProtocol.Server;
using TerseSharp.Core;
using TerseSharp.Server.Tools;

namespace TerseSharp.UnitTests;

public sealed partial class RetryNoteTests
{
    private static readonly TerseErrorCode[] Holdable =
    [
        TerseErrorCode.CompileRegression,
        TerseErrorCode.PolicyViolation,
        TerseErrorCode.SymbolNotFound,
        TerseErrorCode.AmbiguousSymbol,
        TerseErrorCode.InvalidArgument,
    ];

    [Fact]
    public void EveryRetryNote_NamesOnlyParametersItsToolDeclares()
    {
        var declared = Advertised();

        Assert.NotEmpty(RetryNote.Tools);

        foreach (var tool in RetryNote.Tools)
        {
            Assert.True(declared.ContainsKey(tool), tool + " is not an advertised tool");

            foreach (var note in Notes(tool))
            {
                foreach (var named in Named(note))
                    Assert.True(declared[tool].Contains(named), tool + " names " + named + "=, which it does not declare: " + note);
            }
        }
    }

    [Fact]
    public void EveryToolThatCanHoldARejection_HasItsOwnRetryNote()
    {
        var advertised = Advertised();

        Assert.NotEmpty(advertised);

        foreach (var (tool, parameters) in advertised)
        {
            if (parameters.Contains("retryWith"))
                Assert.Contains(tool, RetryNote.Tools);
        }
    }

    [Fact]
    public void EveryRetryNote_IsDistinctPerToolWhereTheRetryFormDiffers()
    {
        Assert.NotEqual(
            RetryNote.For("add_member", TerseErrorCode.SymbolNotFound, 1),
            RetryNote.For("replace_symbol", TerseErrorCode.SymbolNotFound, 1));

        Assert.NotEqual(
            RetryNote.For("write_text", TerseErrorCode.SymbolNotFound, 1),
            RetryNote.For("replace_symbol_body", TerseErrorCode.SymbolNotFound, 1));
    }

    private static IEnumerable<string> Notes(string tool)
    {
        foreach (var code in Holdable)
        {
            yield return RetryNote.For(tool, code, 1);
            yield return RetryNote.For(tool, code, 2);
        }
    }

    private static IEnumerable<string> Named(string note)
    {
        foreach (var match in NameBeforeEquals().Matches(note).Cast<Match>())
            yield return match.Groups[1].Value;
    }

    [GeneratedRegex(@"(?<![<\w])([a-z][A-Za-z0-9]*)=")]
    private static partial Regex NameBeforeEquals();

    private static Dictionary<string, HashSet<string>> Advertised()
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var type in typeof(RetryNote).Assembly.GetTypes())
        {
            if (type.GetCustomAttribute<McpServerToolTypeAttribute>() is null)
                continue;

            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (method.GetCustomAttribute<McpServerToolAttribute>() is { Name: { Length: > 0 } name })
                    map[name] = [.. method.GetParameters().Select(parameter => parameter.Name!)];
            }
        }

        return map;
    }

    [Fact]
    public void WriteText_SingleFileRefusalNote_NamesTheTokenAndTheFlagAndForbidsReSendingContent()
    {
        var note = RetryNote.For("write_text", TerseErrorCode.InvalidArgument, 1);

        Assert.Contains("retryWith=<the token below> plus the one flag the remedy names", note, StringComparison.Ordinal);
        Assert.Contains("force=true for a new or uncompiled .cs file", note, StringComparison.Ordinal);
        Assert.Contains("content= again re-sends the whole file", note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("write_text", "files= with only the corrected files")]
    [InlineData("edit_text", "edits= beside it corrects them in the order they were held")]
    public void For_ARolledBackBatch_SaysHowToCorrectOneEntry(string tool, string clause) =>
        Assert.Contains(clause, RetryNote.For(tool, TerseErrorCode.CompileRegression, 2), StringComparison.Ordinal);

    [Fact]
    public void Previewed_ForWriteText_NamesOnlyParametersWriteTextDeclaresAndNeverAnotherTool()
    {
        var note = RetryNote.Previewed("write_text");

        Assert.Equal(["usings", "content", "files"], Named(note));
        Assert.All(Named(note), named => Assert.Contains(named, Advertised()["write_text"]));
        Assert.DoesNotContain("replace_symbol", note, StringComparison.Ordinal);
        Assert.Contains("edit_text takes this token too", note, StringComparison.Ordinal);
        Assert.Equal(RetryNote.RolledBack, RetryNote.Previewed("edit_text"));
    }

    [Fact]
    public void TheRolledBackPreviewAndUnplacedNotes_NameOnlyParametersTheirToolsDeclare()
    {
        var declared = Advertised();

        foreach (var tool in new[] { "replace_symbol", "add_member" })
        {
            foreach (var named in Named(RetryNote.RolledBack))
                Assert.True(declared[tool].Contains(named), tool + " names " + named + "=, which it does not declare: " + RetryNote.RolledBack);
        }

        foreach (var named in Named(RetryNote.Unplaced))
            Assert.True(declared["add_member"].Contains(named), "add_member names " + named + "=, which it does not declare: " + RetryNote.Unplaced);

        Assert.Contains("before=", RetryNote.Unplaced, StringComparison.Ordinal);
    }
}
