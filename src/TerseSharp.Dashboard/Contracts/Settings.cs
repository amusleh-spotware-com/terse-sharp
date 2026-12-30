namespace TerseSharp.Dashboard.Contracts;

public sealed record DashboardSettings(bool Enabled, int Days, int Megabytes, int CapturedCharacters)
{
    public const int MaxDays = 365;
    public const int MaxMegabytes = 1024;
    public const int MaxCapturedCharacters = 20_000;

    public static DashboardSettings Default { get; } = new(Enabled: false, Days: 30, Megabytes: 64, CapturedCharacters: 2_000);

    public decimal? PricePerMillion { get; init; }

    public string? Fault() => this switch
    {
        { Days: < 1 or > MaxDays } => "days takes 1 to 365",
        { Megabytes: < 1 or > MaxMegabytes } => "megabytes takes 1 to 1024",
        { CapturedCharacters: < 0 or > MaxCapturedCharacters } => "captured characters takes 0 to 20000",
        { PricePerMillion: < 0 or > 1000 } => "price takes 0 to 1000",
        _ => null,
    };
}

public sealed record StorageUse(string Folder, int Files, long Bytes, DateTimeOffset? Oldest);

public sealed record SettingsReport(DashboardSettings Settings, StorageUse Storage, string Version);

public sealed record ClearRequest(string? Repository);

public sealed record ClearResult(int Deleted, int Kept);

public sealed record ChangeNotice(long Version, bool Recording);

public sealed record ApiFault(string Message);
