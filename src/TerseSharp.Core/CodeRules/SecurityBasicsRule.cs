using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class SecurityBasicsRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. Shapes().Select(InProduct),
    ];

    private static ImmutableArray<CodeRule> Shapes() =>
    [
        .. CertificateShapes.Rules,
        .. SqlTextShapes.Rules,
        .. QueryTextShapes.Rules,
        .. ConstantKeyShapes.Rules,
        .. PasswordDigestShapes.Rules,
        .. TypedPayloadShapes.Rules,
        .. ProcessArgumentShapes.Rules,
        .. ArchivePathShapes.Rules,
        .. StackLengthShapes.Rules,
        .. XmlResolverShapes.Rules,
        .. SecretComparisonShapes.Rules,
        .. WeakRandomShapes.Rules,
        .. ConstantSecretShapes.Rules,
        .. OpenPipeShapes.Rules,
        .. OpenPatternShapes.Rules,
    ];

    private static CodeRule InProduct(CodeRule rule) => rule with
    {
        Judge = (node, context) => rule.Judge(node, context) is { IsDefaultOrEmpty: false } hits && !context.IsTest ? hits : [],
    };
}
