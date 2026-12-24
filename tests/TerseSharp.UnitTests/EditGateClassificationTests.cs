using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;

namespace TerseSharp.UnitTests;

public sealed class EditGateClassificationTests
{
    private const string MissingMock = "CS0246 C:\\repo\\tests\\OrderTests.cs: The type or namespace name 'Mock<>' could not be found";

    private const string RealRegression = "CS0161 C:\\repo\\src\\OrderService.cs: not all code paths return a value";

    [Fact]
    public void AnUnresolvedNameTheProjectAlreadyFailedToResolve_IsNotCountedAsIntroduced()
    {
        var baseline = new Dictionary<string, int>(StringComparer.Ordinal) { [MissingMock] = 2 };

        Assert.True(EditGate.Unresolvable(MissingMock, [], baseline));
    }

    [Fact]
    public void AnUnresolvedNameInAFileThatDidNotExistBefore_IsNotCountedAsIntroduced()
    {
        var arrived = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "C:\\repo\\tests\\OrderTests.cs" };

        Assert.True(EditGate.Unresolvable(MissingMock, arrived, []));
    }

    [Fact]
    public void AnUnresolvedNameInAFileThatAlreadyCompiled_IsStillARegression() =>
        Assert.False(EditGate.Unresolvable(MissingMock, [], []));

    [Fact]
    public async Task IntroducedAsync_WhenTheDiagnosticPassIsCancelled_SaysTheEditLandedInsteadOfThrowing()
    {
        using var workspace = new AdhocWorkspace();
        var document = workspace.AddProject("Probe", LanguageNames.CSharp).AddDocument("Probe.cs", "class Probe { }");
        var edited = document.WithText(SourceText.From("class Probe { object Value => Missing; }")).Project.Solution;

        var forced = await ForcedEdit.IntroducedAsync(
            new EditOptions("edit_text", DryRun: false, AllowErrors: true),
            new SolutionChange(document.Project.Solution, edited, [document.Id], AppContext.BaseDirectory),
            CompilationDiscard.Load,
            new CancellationToken(canceled: true));

        Assert.StartsWith("\nWARNING errors=uncounted - the edit landed", forced.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Introduced_CountsEveryNewOccurrenceAndNamesTheFirstFive()
    {
        var before = new Dictionary<string, int>(StringComparer.Ordinal) { ["CS0029 A.cs: old"] = 1, ["CS0103 A.cs: n0"] = 1 };
        var after = new Dictionary<string, int>(before, StringComparer.Ordinal) { ["CS0103 A.cs: n0"] = 3 };

        for (var index = 1; index < 6; index++)
            after["CS0103 A.cs: n" + index.ToString(CultureInfo.InvariantCulture)] = 1;

        var note = ErrorSites.Introduced(before, after);

        Assert.StartsWith("\nWARNING introduced errors=+7, landed by allowErrors=true\nCS0103 A.cs: n0\n", note, StringComparison.Ordinal);
        Assert.EndsWith("CS0103 A.cs: n4\nget_diagnostics lists the rest", note, StringComparison.Ordinal);
        Assert.DoesNotContain("CS0029", note, StringComparison.Ordinal);
        Assert.Empty(ErrorSites.Introduced(after, before));
    }

    [Fact]
    public void AnErrorThatIsNotAnUnresolvedName_IsAlwaysARegression()
    {
        var baseline = new Dictionary<string, int>(StringComparer.Ordinal) { [RealRegression] = 1 };
        var arrived = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "C:\\repo\\src\\OrderService.cs" };

        Assert.False(EditGate.Unresolvable(RealRegression, arrived, baseline));
    }

    [Fact]
    public void AMissingNamespace_IsClassifiedTheSameWayAsAMissingType()
    {
        const string MissingNamespace = "CS0234 C:\\repo\\tests\\OrderTests.cs: The type or namespace name 'Moq' does not exist";
        var baseline = new Dictionary<string, int>(StringComparer.Ordinal) { [MissingNamespace] = 1 };

        Assert.True(EditGate.Unresolvable(MissingNamespace, [], baseline));
    }

    [Fact]
    public void Unimplemented_ForAddMember_NamesTheOneCallThatLandsTheInterfaceMemberAndEveryImplementation()
    {
        var remedy = Errors.Unimplemented(["Fixture.Trading.NullOrderRepository"], "add_member");

        Assert.StartsWith("the new member is declared in no implementation: Fixture.Trading.NullOrderRepository", remedy, StringComparison.Ordinal);
        Assert.Contains("add_member typeSymbolIds=[", remedy, StringComparison.Ordinal);
        Assert.Contains("\"Fixture.Trading.NullOrderRepository\"", remedy, StringComparison.Ordinal);
        Assert.DoesNotContain("allowErrors=true", remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void Unimplemented_ForAToolThatHoldsARetryToken_NamesTheTokenAndThenTheBatchThatLandsTheImplementations()
    {
        var remedy = Errors.Unimplemented(["Fixture.Trading.NullOrderRepository"], "replace_symbol");

        Assert.Contains("allowErrors=true and the retryWith token below", remedy, StringComparison.Ordinal);
        Assert.Contains("add_member typeSymbolIds=[", remedy, StringComparison.Ordinal);
    }

    [Fact]
    public void Unimplemented_ForAToolThatCannotHoldOne_TellsItToSendTheMembersInTheSameEdit()
    {
        var remedy = Errors.Unimplemented(["Fixture.Trading.NullOrderRepository"], "write_text");

        Assert.DoesNotContain("retryWith", remedy, StringComparison.Ordinal);
        Assert.Contains("add the member to each of those types in the same edit", remedy, StringComparison.Ordinal);
    }
}
