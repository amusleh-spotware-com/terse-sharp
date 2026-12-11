namespace TerseSharp.Core;

public readonly record struct ProjectTarget(string Path, string Root)
{
    public string Shown => PositionFormat.Relative(Root, System.IO.Path.GetFullPath(Path));
}
