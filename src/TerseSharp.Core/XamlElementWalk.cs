using System.Xml.Linq;

namespace TerseSharp.Core;

internal sealed class XamlElementWalk
{
    private readonly Dictionary<XName, SiblingCount> siblings = [];
    private readonly Stack<Step> pending = new();

    private XamlElementWalk(XElement root) => pending.Push(new(root, root.Name.LocalName));

    public static List<XamlElementInfo> Under(XElement root)
    {
        var walk = new XamlElementWalk(root);
        List<XamlElementInfo> found = [];

        while (walk.pending.TryPop(out var step))
        {
            found.Add(new(step.Element, step.Path, XamlDocument.Line(step.Element)));
            walk.Descend(step);
        }

        return found;
    }

    private void Descend(Step parent)
    {
        siblings.Clear();

        foreach (var child in parent.Element.Elements())
            siblings[child.Name] = siblings.GetValueOrDefault(child.Name).More();

        var from = pending.Count;
        Step[] children = siblings.Count is 0 ? [] : [.. parent.Element.Elements().Select(child => new Step(child, parent.Path + "/" + Segment(child.Name)))];

        for (var index = children.Length - 1; index >= 0; index--)
            pending.Push(children[index]);
    }

    private string Segment(XName name)
    {
        var count = siblings[name];

        siblings[name] = count.Next();

        return count.Total > 1 ? string.Create(CultureInfo.InvariantCulture, $"{name.LocalName}[{count.Given}]") : name.LocalName;
    }

    private readonly record struct Step(XElement Element, string Path);

    private readonly record struct SiblingCount(int Total, int Given)
    {
        public SiblingCount More() => this with { Total = Total + 1 };

        public SiblingCount Next() => this with { Given = Given + 1 };
    }
}
