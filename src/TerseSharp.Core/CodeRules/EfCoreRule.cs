using System.Collections.Immutable;

namespace TerseSharp.Core.CodeRules;

internal static class EfCoreRule
{
    public static ImmutableArray<CodeRule> Rules { get; } =
    [
        .. EfQueryFilters.Rules,
        .. EfSavePairs.Rules,
        .. EfTransactions.Rules,
        .. EfSqlTexts.Rules,
        .. EfDefaults.Rules,
        .. EfConverters.Rules,
        .. EfDecimals.Rules,
        .. EfUntranslated.Rules,
        .. EfProjections.Rules,
        .. EfMemoryFilters.Rules,
        .. EfSorts.Rules,
        .. EfNullCollections.Rules,
        .. EfPools.Rules,
        .. EfSilencedChanges.Rules,
        .. EfKeys.Rules,
        .. EfMigrationSteps.Rules,
    ];
}
