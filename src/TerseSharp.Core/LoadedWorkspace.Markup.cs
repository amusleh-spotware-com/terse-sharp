using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public sealed partial class LoadedWorkspace
{
    private readonly List<MarkupBirth> births = [];

    internal void Bear(MarkupBirth[] born)
    {
        Sync.Disturb();

        lock (historyGate)
        {
            foreach (var birth in born.Where(birth => !birth.IsHeldIn(Solution)))
            {
                TakePage(workspace, birth.Page);
                TakeMetadata(workspace, birth.Metadata);
                Solution = birth.AddedTo(Solution);
                births.Add(birth);
            }
        }
    }

    private Solution WithBirths(Solution forked) =>
        births.Aggregate(MarkupBirth.Without(Solution, forked), static (current, birth) => birth.AddedTo(current));

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnAdditionalDocumentAdded")]
    private static extern void TakePage(Workspace workspace, DocumentInfo page);

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnAnalyzerConfigDocumentAdded")]
    private static extern void TakeMetadata(Workspace workspace, DocumentInfo metadata);
}
