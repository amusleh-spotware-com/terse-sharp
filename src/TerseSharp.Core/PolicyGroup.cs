using System.Collections.Immutable;

namespace TerseSharp.Core;

public enum PolicyGroup
{
    Structure,
    Strings,
    Async,
    Exceptions,
    Lifetime,
    Values,
    Dates,
    PatternMatching,
    Performance,
    ModernApi,
    Security,
    Types,
    Functional,
    Frameworks,
    Generators,
    Bans,
    Conventions,
}

public sealed record PolicyGroupInfo(PolicyGroup Group, string Key, PolicyAction Default, ImmutableArray<string> Analyzers);

public static class PolicyGroups
{
    public static IReadOnlyList<PolicyGroupInfo> All { get; } =
    [
        Warned(PolicyGroup.Strings, "strings", "CA1304", "CA1305", "CA1309", "CA1310", "CA1311"),
        Warned(PolicyGroup.Async, "async", "CA2012", "CA2016", "CA2027"),
        Warned(PolicyGroup.Exceptions, "exceptions", "CA2200", "CA2208", "CA2219"),
        Warned(PolicyGroup.Lifetime, "lifetime", "CA2002"),
        Warned(PolicyGroup.Values, "values", "CA1806", "CA2022"),
        Warned(PolicyGroup.Dates, "dates"),
        Warned(PolicyGroup.PatternMatching, "patternMatching", "IDE0019", "IDE0020", "IDE0041", "IDE0066", "IDE0078", "IDE0083", "IDE0260"),
        Warned(PolicyGroup.Performance, "performance", "CA1827", "CA1829", "CA1845", "CA1846", "CA1854", "CA1858", "CA1860", "CA1861", "CA1862", "CA1864", "CA1865", "CA1866", "CA1868", "CA1869", "CA1870", "CA1872", "CA1874", "CA1875"),
        Warned(PolicyGroup.ModernApi, "modernApi", "IDE0028", "CA2026", "CA2028"),
        Warned(PolicyGroup.Security, "security", "CA5350", "CA5351", "CA5359", "CA5358", "CA5380", "CA5389", "CA5390", "CA5397", "CA5404", "CA2326", "CA2350", "ASP0026"),
        Warned(PolicyGroup.Types, "types"),
        Quiet(PolicyGroup.Functional, "functional"),
        Warned(PolicyGroup.Frameworks, "frameworks", "ASP0018", "CA3003", "EF1001", "EF1002", "EF1003", "EF1004", "CA2100", "UNT0006", "UNT0007", "UNT0008", "UNT0010", "UNT0011", "UNT0023", "UNT0029", "UNT0033", "SYSLIB1034", "SYSLIB1045", "SYSLIB1054", "BL0001", "BL0002", "BL0003", "BL0004", "BL0005", "BL0006", "BL0007", "BL0008", "BL0009", "BL0010", "BL0011", "BL0012", "BL0013", "BL0014", "BL0015", "S6797", "S6798", "S6800", "xUnit1031", "xUnit1048", "xUnit1051", "xUnit2021", "NUnit2023", "NUnit2059", "MSTEST0032", "MSTEST0040", "MSTEST0058", "Moq1200", "CA2017", "CA2023", "CA2254", "WPF0001", "WPF0002", "WPF0003", "WPF0004", "WPF0010", "WPF0011", "WPF0012", "WPF0013", "WPF0014", "WPF0015", "WPF0016", "WPF0017", "WPF0019", "WPF0020", "WPF0021", "WPF0022", "WPF0030", "WPF0031", "WPF0032", "WPF0035", "WPF0036", "WPF0040", "WPF0042", "WPF0043", "INPC003", "INPC005", "INPC008", "INPC009", "INPC010", "INPC011", "WFO1000", "AVP1010", "AVP1011", "AVP1013", "AVP1020", "AVP1021", "AVP1022", "AVP1030", "AVP1031", "AVP1032", "AVP1040", "MVVMTK0034", "MVVMTK0039"),
        Warned(PolicyGroup.Generators, "generators", "RS1024", "RS1035", "RS1036", "RS1038", "RS1041", "RS1042"),
        Quiet(PolicyGroup.Bans, "bans"),
        Quiet(PolicyGroup.Conventions, "conventions"),
    ];

    public static PolicyGroupInfo? ByKey(string key) =>
        All.FirstOrDefault(info => string.Equals(info.Key, key, StringComparison.OrdinalIgnoreCase));

    public static PolicyAction DefaultOf(PolicyGroup group) =>
        All.FirstOrDefault(info => info.Group == group)?.Default ?? PolicyAction.Warn;

    public static string Keys() => string.Join(", ", All.Select(static info => info.Key));

    private static PolicyGroupInfo Warned(PolicyGroup group, string key, params ImmutableArray<string> analyzers) =>
        new(group, key, PolicyAction.Warn, analyzers);

    private static PolicyGroupInfo Quiet(PolicyGroup group, string key) =>
        new(group, key, PolicyAction.Off, []);
}
