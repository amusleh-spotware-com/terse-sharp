using TerseSharp.Core;
namespace TerseSharp.UnitTests;

public sealed class RazorListingTests
{
    private static readonly string[] Files =
    [
        "Zero.razor", "App.razor", "notes.md", "Pages/Home.razor", "Pages/Admin/Users.cshtml", "Pages/Admin/Audit.razor", "Pages/Admin.razor",
        "Pages.Shared/Menu.razor", "Shared/Deep/Er/Leaf.razor", "Shared/Main.razor", "obj/Hidden.razor", "Shared/Main_razor.g.cs", "Alpha/Only.razor",
    ];

    [Fact]
    public void Of_ForANestedTree_ListsTheFilesAndTheOrderOfTheWalk()
    {
        var root = Directory.CreateTempSubdirectory("terse-razor-listing-");

        try
        {
            foreach (var file in Files)
            {
                var path = Path.Combine(root.FullName, file.Replace('/', Path.DirectorySeparatorChar));

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, string.Empty);
            }

            var walked = RazorFiles.Enumerate(root.FullName).ToArray();

            Assert.Equal(10, walked.Length);
            Assert.Equal(walked, WalkOrder.Of(PathIndex.Build(root.FullName), RazorFiles.IsAuthored));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
