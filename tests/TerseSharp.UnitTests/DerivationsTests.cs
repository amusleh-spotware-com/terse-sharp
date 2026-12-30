using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using TerseSharp.Core;
using TerseSharp.Core.CodeRules;

namespace TerseSharp.UnitTests;

public sealed class DerivationsTests
{
    [Theory]
    [InlineData("public class Child : Base { }", true, true)]
    [InlineData("public class Child : Base { }", false, true)]
    [InlineData("public class Store<T> where T : Base { }", true, true)]
    [InlineData("public class Store<T> where T : Base { }", false, true)]
    [InlineData("public class Many : System.Collections.Generic.List<Base> { }", true, false)]
    [InlineData("public class Many : System.Collections.Generic.List<Base> { }", false, false)]
    [InlineData("public class Many<T> where T : System.Collections.Generic.List<Base> { }", false, false)]
    [InlineData("public class Based(Base held) : object { public Base Held => held; }", false, false)]
    [InlineData("public class Store<T> where T : global::Base { }", false, true)]
    [InlineData("using Root = Base; public class Child : Root { }", true, true)]
    [InlineData("using Root = Base; public class Child : Root { }", false, true)]
    [InlineData("using Root = Base; public class Holder { Root held = new(); }", false, false)]
    [InlineData("public class Holder { Base held = new(); }", true, false)]
    [InlineData("public class Holder { Base held = new(); }", false, false)]
    public async Task IsExtended_ByAProjectThatReferencesThisOne_AnswersCompiledOrParsed(string dependent, bool compiled, bool extended)
    {
        using var workspace = new AdhocWorkspace();
        var core = Added(workspace, "Core", "public class Base { }", null);
        await ReadAsync(workspace, Added(workspace, "App", dependent, null, new ProjectReference(core)), compiled);
        var judged = await JudgedAsync(workspace, core);

        Assert.Equal(extended, Derivations.IsExtended(judged.Symbol, judged.Context));
    }

    [Theory]
    [InlineData("class Tests { object held = new Mock<Base>(); }", true)]
    [InlineData("class Tests { object held = Substitute.For<Shop.Base>(); }", true)]
    [InlineData("class Tests { object held = new System.Collections.Generic.List<Base>(); }", false)]
    public async Task Judge_ForAClassATestProjectMocks_IsSilent(string tests, bool silent)
    {
        using var workspace = new AdhocWorkspace();
        var core = Added(workspace, "Core", "public class Base { }", null);
        await ReadAsync(workspace, Added(workspace, "App", tests, null, new ProjectReference(core)), compiled: false);
        var judged = await JudgedAsync(workspace, core);

        Assert.Equal(silent, SealedByDefaultRule.Rules[0].Judge(judged.Type, judged.Context).IsEmpty);
    }

    [Fact]
    public async Task Judge_ForAnAbstractBaseAnotherProjectDerivesFrom_IsSilent()
    {
        using var workspace = new AdhocWorkspace();
        var core = Added(workspace, "Core", "public abstract class Base { }", null);
        await ReadAsync(workspace, Added(workspace, "App", "public class Child : Base { }", null, new ProjectReference(core)), compiled: true);
        var judged = await JudgedAsync(workspace, core);

        Assert.Empty(ClosedByDefaultRule.Rules[0].Judge(judged.Type, judged.Context));
    }

    [Theory]
    [InlineData("public abstract class Base { }", "<PackageId>Shop</PackageId>", true)]
    [InlineData("abstract class Base { }", "<PackageId>Shop</PackageId>", false)]
    [InlineData("public abstract class Base { }", "<IsPackable>false</IsPackable><PackageId>Shop</PackageId>", false)]
    [InlineData("public abstract class Base { }", "", false)]
    public async Task Judge_ForAnAbstractBaseOfAProjectThatPacks_LeavesOnlyThePublicOne(string source, string properties, bool silent)
    {
        MsBuildBootstrap.Ensure();
        var folder = Directory.CreateTempSubdirectory("terse-packs-");

        try
        {
            var project = Path.Combine(folder.FullName, "Core.csproj");
            await File.WriteAllTextAsync(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net11.0</TargetFramework>" + properties + "</PropertyGroup></Project>", TestContext.Current.CancellationToken);
            using var workspace = new AdhocWorkspace();
            var judged = await JudgedAsync(workspace, Added(workspace, "Core", source, project));

            Assert.Equal(silent, ClosedByDefaultRule.Rules[0].Judge(judged.Type, judged.Context).IsEmpty);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static ProjectId Added(AdhocWorkspace workspace, string name, string source, string? path, params ReadOnlySpan<ProjectReference> references)
    {
        var id = ProjectId.CreateNewId();
        var trusted = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(static file => Path.GetFileName(file).StartsWith("System.", StringComparison.Ordinal))
            .Select(static file => MetadataReference.CreateFromFile(file));

        workspace.AddProject(ProjectInfo.Create(id, VersionStamp.Create(), name, name, LanguageNames.CSharp, path)
            .WithParseOptions(new CSharpParseOptions(LanguageVersion.Preview))
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary))
            .WithProjectReferences([.. references])
            .WithMetadataReferences([.. trusted, MetadataReference.CreateFromFile(typeof(FactAttribute).Assembly.Location)]));
        workspace.AddDocument(id, name + ".cs", SourceText.From(source));

        return id;
    }

    private static async Task ReadAsync(AdhocWorkspace workspace, ProjectId id, bool compiled)
    {
        var project = workspace.CurrentSolution.GetProject(id)!;

        await project.Documents.Single().GetSyntaxRootAsync(TestContext.Current.CancellationToken);

        if (compiled)
            await project.GetCompilationAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<Judged> JudgedAsync(AdhocWorkspace workspace, ProjectId id)
    {
        var document = workspace.CurrentSolution.GetProject(id)!.Documents.Single();
        var root = await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken);
        var model = (await document.GetSemanticModelAsync(TestContext.Current.CancellationToken))!;
        var type = root!.DescendantNodes().OfType<TypeDeclarationSyntax>().First();
        var context = new RuleContext(PolicyOptions.Off, model) { Project = document.Project, Compilations = [model.Compilation] };

        return new(type, Assert.IsType<INamedTypeSymbol>(context.DeclaredBy(type), exactMatch: false), context);
    }

    private sealed record Judged(TypeDeclarationSyntax Type, INamedTypeSymbol Symbol, RuleContext Context);
}
