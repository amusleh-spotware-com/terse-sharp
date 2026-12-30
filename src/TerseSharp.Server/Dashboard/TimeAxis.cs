namespace TerseSharp.Server.Dashboard;

internal sealed record TimeAxis(int Days, TimeZoneInfo Zone)
{
    private static readonly TimeSpan Hour = TimeSpan.FromHours(1);

    private TimeSpan Width => Days switch
    {
        1 => Hour,
        > 1 and <= 7 => Hour * 6,
        _ => TimeSpan.FromDays(1),
    };

    public DateTimeOffset Local(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, Zone);

    public DateTimeOffset BucketOf(DateTimeOffset at)
    {
        var local = Local(at);
        var into = TimeSpan.FromTicks(local.TimeOfDay.Ticks % Width.Ticks);

        return Width == Hour ? local - into : Placed(local.DateTime - into);
    }

    public DateTimeOffset Next(DateTimeOffset start) => Width == Hour ? BucketOf(start + Hour) : Placed(start.DateTime + Width);

    private DateTimeOffset Placed(DateTime wall) => new(wall, Zone.GetUtcOffset(wall));
}
