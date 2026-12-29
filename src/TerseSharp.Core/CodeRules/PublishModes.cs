using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace TerseSharp.Core.CodeRules;

internal readonly record struct PublishModes(bool Aot, bool Trimmed, bool SingleFile)
{
    public static PublishModes Every { get; } = new(true, true, true);

    public bool Any => Aot || Trimmed || SingleFile;

    public bool LosesMembers => Aot || Trimmed;

    public bool LosesFiles => Aot || SingleFile;

    public static PublishModes Read(Project project) => Read(project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GlobalOptions);

    private static PublishModes Read(AnalyzerConfigOptions options) =>
        new(IsOn(options, "build_property.EnableAotAnalyzer"), IsOn(options, "build_property.EnableTrimAnalyzer"), IsOn(options, "build_property.EnableSingleFileAnalyzer"));

    private static bool IsOn(AnalyzerConfigOptions options, string property) =>
        options.TryGetValue(property, out var value) && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
}
