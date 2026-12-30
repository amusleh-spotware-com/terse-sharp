using System.Globalization;
using System.Text;

namespace TerseSharp.Dashboard.Charts;

public sealed record ChartScale(double Top, double Step)
{
    private const int Intervals = 4;

    public static ChartScale Over(double highest)
    {
        var rough = Math.Max(highest, Intervals) / Intervals;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(rough)));
        var step = magnitude * (rough / magnitude) switch
        {
            <= 1 => 1,
            <= 2 => 2,
            <= 2.5 when magnitude >= 10 => 2.5,
            <= 5 => 5,
            _ => 10,
        };

        return new(step * Math.Ceiling(Math.Max(highest, Intervals) / step), step);
    }

    public IEnumerable<double> Ticks() => Enumerable.Range(0, (int)Math.Round(Top / Step) + 1).Select(index => index * Step);

    public double Height(double value) => Math.Clamp(value / Top * 100, 0, 100);

    public string Line(IReadOnlyList<double> values)
    {
        var path = new StringBuilder();

        for (var index = 0; index < values.Count; index++)
            path.Append(CultureInfo.InvariantCulture, $"{(index is 0 ? 'M' : 'L')}{Across(index, values.Count):0.###} {100 - Height(values[index]):0.###}");

        return path.ToString();
    }

    public string Area(IReadOnlyList<double> values) => values.Count is 0
        ? string.Empty
        : string.Create(CultureInfo.InvariantCulture, $"{Line(values)}L{Across(values.Count - 1, values.Count):0.###} 100L{Across(0, values.Count):0.###} 100Z");

    public static double Across(int index, int count) => count is 0 ? 0 : (index + 0.5) / count * 100;

    public static string Percent(double value) => value.ToString("0.###", CultureInfo.InvariantCulture) + "%";

    public static bool Labels(int index, int count, int most)
    {
        var every = Math.Max(1, (int)Math.Ceiling((double)count / most));

        return index % every == every / 2;
    }
}

public sealed record ChartSeries(string Name, string Color, IReadOnlyList<double> Values);
