namespace TerseSharp.UnitTests;

internal static class OtherTree
{
    public static DirectoryInfo Create(string prefix) => Directory.CreateDirectory(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
        prefix + Guid.NewGuid().ToString("N")));
}
