namespace TerseSharp.Core;

internal readonly record struct PolicyCount(string Subject, int Measure)
{
    private const string Repeated = " times";

    public static bool Judges(PolicyRule rule) =>
        rule is PolicyRule.TypeMethods or PolicyRule.FieldsPerType or PolicyRule.ConstructorDependencies or PolicyRule.DuplicatedLiterals;

    public static PolicyCount? From(PolicyFinding finding)
    {
        if (!Judges(finding.Rule))
            return null;

        var counted = Counted(finding.Measured);
        var digits = counted[(counted.LastIndexOf(' ') + 1)..];

        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var measure)
            ? new PolicyCount(string.Concat(finding.Key, "|", counted[..^digits.Length]), measure)
            : null;
    }

    private static ReadOnlySpan<char> Counted(ReadOnlySpan<char> measured) => measured.EndsWith(Repeated, StringComparison.Ordinal)
        ? measured[..^Repeated.Length]
        : measured[..Math.Max(measured.IndexOf(' '), 0)];
}
