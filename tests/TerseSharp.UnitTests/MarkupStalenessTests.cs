using TerseSharp.Core;

namespace TerseSharp.UnitTests;

[Collection(nameof(FixtureSolutionCollection))]
public sealed class MarkupStalenessTests
{
    [Fact]
    public async Task Indexes_AfterAFileAppearedAndWentWithNoWatcherEvent_FollowIt()
    {
        var token = TestContext.Current.CancellationToken;
        using var loaded = await TemporaryWorkspace.OpenAsync(token);
        var view = Path.Combine(loaded.Files.ProjectDirectory, "Appeared.xaml");
        var strings = Path.Combine(loaded.Files.ProjectDirectory, "Appeared.resx");

        await loaded.MaterialiseAsync(token);
        loaded.Sync.Watching();

        Assert.Null(loaded.Workspace.Indexes.Xaml().Record(view));
        Assert.Null(loaded.Workspace.Indexes.Resx().FamilyOf(strings));

        await File.WriteAllTextAsync(view, "<Grid/>", token);
        await File.WriteAllTextAsync(strings, "<root/>", token);
        await loaded.SyncAsync(view, token);
        await loaded.SyncAsync(strings, token);

        Assert.NotNull(loaded.Workspace.Indexes.Xaml().Record(view));
        Assert.NotNull(loaded.Workspace.Indexes.Resx().FamilyOf(strings));

        File.Delete(view);
        File.Delete(strings);
        await loaded.SyncAsync(view, token);
        await loaded.SyncAsync(strings, token);

        Assert.Null(loaded.Workspace.Indexes.Xaml().Record(view));
        Assert.Null(loaded.Workspace.Indexes.Resx().FamilyOf(strings));
    }

    [Fact]
    public async Task Registered_AfterAnEdit_NamesWhatTheSourceRegistersNow()
    {
        var token = TestContext.Current.CancellationToken;
        using var loaded = await TemporaryWorkspace.OpenAsync(token);

        await loaded.MaterialiseAsync(token);

        var before = await RazorRegistrations.IndexAsync(loaded.Workspace, token);

        Assert.DoesNotContain("AppearedService", before.Names);
        Assert.Equal(before.Names.Count, (await RazorRegistrations.IndexAsync(loaded.Workspace, token)).Names.Count);

        await File.AppendAllTextAsync(loaded.Files.OrderServicePath, "\npublic static class Appeared { public static void Use(object services) { services.AddScoped<AppearedService>(); services.AddThings(o => { }); } }\n", token);
        loaded.Sync.Notice(loaded.Files.OrderServicePath);
        await loaded.SyncAsync(null, token);

        var after = await RazorRegistrations.IndexAsync(loaded.Workspace, token);

        Assert.Contains("AppearedService", after.Names);
        Assert.Equal(before.Unreadable + 1, after.Unreadable);
    }

    [Fact]
    public void Nearest_ForAnyFolder_IsTheProjectTheFileSystemNames()
    {
        var directory = Directory.CreateTempSubdirectory("terse-projects-");

        try
        {
            foreach (var file in new List<string> { "src/One/One.csproj", "src/One/Sub/a.resx", "src/Two/b.resx", "src/Two/notproj", "src/x.proj" })
            {
                var full = Path.Combine(directory.FullName, file);

                Directory.CreateDirectory(Path.GetDirectoryName(full) ?? string.Empty);
                File.WriteAllText(full, "x");
            }

            var projects = new ProjectFolders(directory.FullName, PathIndex.Build(directory.FullName));

            foreach (var folder in directory.EnumerateDirectories("*", SearchOption.AllDirectories).Append(directory))
                Assert.Equal(ResxProject.Nearest(folder.FullName), projects.Nearest(folder.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
