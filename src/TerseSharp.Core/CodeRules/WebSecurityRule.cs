using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class WebSecurityRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. Shapes().Select(WebStages.InProduct),
    ];

    private static ImmutableArray<CodeRule> Shapes() =>
    [
        .. WebRedirects.Rules,
        .. WebUploads.Rules,
        .. WebPaths.Rules,
        .. WebRequests.Rules,
        .. WebMarkup.Rules,
        .. WebSettings.Rules,
        .. WebAccess.Rules,
        .. WebErrorTexts.Rules,
        .. WebScripts.Rules,
        .. WebEntities.Rules,
        .. WebProxies.Rules,
        .. WebKeyStores.Rules,
    ];
}
