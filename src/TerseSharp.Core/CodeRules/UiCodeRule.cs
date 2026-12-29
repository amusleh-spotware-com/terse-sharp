using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class UiCodeRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. UiThreads.Rules,
        .. UiCollections.Rules,
        .. UiDispatches.Rules,
        .. UiBitmaps.Rules,
        .. UiBitmapStreams.Rules,
        .. UiFreezables.Rules,
        .. UiSharedDefaults.Rules,
        .. UiBindableProperties.Rules,
        .. UiOverrides.Rules,
        .. UiForms.Rules,
        .. UiFormsControls.Rules,
        .. UiContexts.Rules,
        .. UiObservables.Rules,
    ];
}
