namespace TerseSharp.UnitTests;

internal static class OtherTree
{
    public static DirectoryInfo Create(string prefix) => Directory.CreateDirectory(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.Create),
        ".terse-tests",
        prefix + Guid.NewGuid().ToString("N")));
}
