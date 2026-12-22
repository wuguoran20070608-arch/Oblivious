namespace Oblivious.Core;

public enum ForecastMetric { Overview, Precipitation, Wind, Humidity, Clouds, Pressure, Ultraviolet, Visibility, Apparent }

public enum PrecipitationKind { Rain, Snow, Mixed, Unspecified }

/// <summary>Water equivalent accumulated over the preceding fifteen minutes. Snow depth is in cm.</summary>
public sealed record QuarterHour(long Instant, DateTime Time, double Amount, double Rain, double Snowfall)
{
    public PrecipitationKind Kind => ForecastTimeline.Kind(Rain, Snowfall);
    public double Rate => Amount * 4;
}

public readonly record struct ForecastRange(int First, int Count)
{
    public int Limit => First + Count;
    public bool Contains(int index) => First <= index && index < Limit;
}

public sealed record ForecastDate(Day Daily, ForecastRange Range, int DayCode, int NightCode,
    double DayCloud, double NightCloud, bool Complete)
{
    public DateTime Date => Daily.Date;
}

/// <summary>
/// One sequence for graph, navigation and list. The time axis is in instants, grouping is in city time.
/// The rolling window shows some context before now. A selected calendar day may have 23 or 25 slots.
/// </summary>
public sealed class ForecastTimeline
{
    public Hour[] Samples { get; }
    public ForecastDate[] Dates { get; }
    public int Current { get; }
    public int Today { get; }
    public QuarterHour[] ShortRain { get; }
    public ForecastRange Rolling => new(Math.Clamp(Current - 2, 0, Math.Max(0, Samples.Length - 24)), Math.Min(24, Samples.Length));
    public int TomorrowMorning => Array.FindIndex(Samples, h => h.Time.Date == Dates[Today].Date.AddDays(1) && h.Time.Hour == 8);

    public ForecastTimeline(Hour[] samples, int current, Day[] days, QuarterHour[] shortRain)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)current, (uint)samples.Length);
        Samples = samples;
        Current = current;
        ShortRain = shortRain;
        var dates = new List<ForecastDate>();
        for (int i = 0; i < samples.Length;)
        {
            int first = i;
            DateTime date = samples[i].Time.Date;
            while (i < samples.Length && samples[i].Time.Date == date) i++;
            var segment = samples[first..i];
            var finite = segment.Where(h => double.IsFinite(h.Temperature)).ToArray();
            var daily = Array.Find(days, d => d.Date == date);
            var complete = segment.Length is >= 23 and <= 25 && segment[0].Time.Hour == 0 && segment[^1].Time.Hour == 23;
            var daylight = segment.Where(h => h.IsDay).ToArray();
            var night = segment.Where(h => !h.IsDay).ToArray();
            int code = daily?.Code ?? Representative(segment, -1);
            daily ??= new Day(date, complete && finite.Length == segment.Length ? finite.Max(h => h.Temperature) : double.NaN,
                complete && finite.Length == segment.Length ? finite.Min(h => h.Temperature) : double.NaN,
                code, complete ? segment.Max(h => h.RainChance) : -1, null, null);
            dates.Add(new ForecastDate(daily, new(first, segment.Length),
                Representative(daylight, -1), Representative(night, -1),
                MeanCloud(daylight), MeanCloud(night), complete));
        }
        Dates = dates.ToArray();
        Today = DateOf(current);
    }

    public static ForecastTimeline From(Weather w) => w.Timeline ?? new ForecastTimeline(w.Hours, 0, w.Days, []);
    public int DateOf(int index) => Array.FindIndex(Dates, d => d.Range.Contains(index));
    public int Find(long instant) => Array.FindIndex(Samples, h => h.Instant == instant);
    public int FindDate(DateTime date) => Array.FindIndex(Dates, d => d.Date == date.Date);
    public int SameHourOn(int index, int day)
    {
        var span = Dates[day].Range;
        int hour = Samples[index].Time.Hour;
        int exact = Array.FindIndex(Samples, span.First, span.Count, h => h.Time.Hour == hour);
        if (exact >= 0) return exact;
        int next = Array.FindIndex(Samples, span.First, span.Count, h => h.Time.Hour > hour);
        return next >= 0 ? next : span.Limit - 1;
    }

    // Pick the most frequent code of this period. Ties prefer a representative hour near its middle.
    private static int Representative(Hour[] period, int fallback)
    {
        var valid = period.Where(h => h.Code >= 0).ToArray();
        return valid.Length == 0 ? fallback : valid.GroupBy(h => h.Code).OrderByDescending(g => g.Count())
            .ThenBy(g => Math.Abs(g.Average(x => x.Instant) - valid[valid.Length / 2].Instant)).First().Key;
    }

    private static double MeanCloud(Hour[] hours) => hours.Select(h => h.Cloud)
        .Where(double.IsFinite).DefaultIfEmpty(double.NaN).Average();

    public static PrecipitationKind Kind(double rainMm, double snowCm) =>
        snowCm > 0 ? (rainMm > 0 ? PrecipitationKind.Mixed : PrecipitationKind.Snow)
        : rainMm > 0 ? PrecipitationKind.Rain : PrecipitationKind.Unspecified;

    public static double Value(Hour h, ForecastMetric metric) => metric switch
    {
        ForecastMetric.Overview => h.Temperature,
        ForecastMetric.Precipitation => h.Precipitation,
        ForecastMetric.Wind => h.WindSpeed,
        ForecastMetric.Humidity => h.Humidity,
        ForecastMetric.Clouds => h.Cloud,
        ForecastMetric.Pressure => h.Pressure,
        ForecastMetric.Ultraviolet => h.Uv,
        ForecastMetric.Visibility => h.VisibilityKm,
        ForecastMetric.Apparent => h.Apparent,
        _ => double.NaN
    };

    public (double Low, double High) Bounds(ForecastDate day, ForecastMetric metric)
    {
        if (metric == ForecastMetric.Overview) return (day.Daily.Low, day.Daily.High);
        if (!day.Complete) return (double.NaN, double.NaN);
        double max = double.NegativeInfinity, min = double.PositiveInfinity;
        for (int i = day.Range.First; i < day.Range.Limit; ++i)
        {
            var value = Value(Samples[i], metric);
            if (!double.IsFinite(value)) continue;
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }
        return double.IsFinite(min) ? (min, max) : (double.NaN, double.NaN);
    }

    // Accumulated water is unknown from the first missing interval onwards.
    public static double[] Cumulative(IEnumerable<double> amounts)
    {
        double total = 0;
        return amounts.Select(amount => total += amount >= 0 && double.IsFinite(amount) ? amount : double.NaN).ToArray();
    }

    public static string UvGrade(double index) => !double.IsFinite(index) ? "—" : index switch
    {
        < 3 => "低", < 6 => "中等", < 8 => "高", < 11 => "很高", _ => "极高"
    };
}

/// <summary>Approximate lunar elongation. Use the selected city's local evening, not the PC's date.</summary>
public readonly record struct MoonPhase(double Fraction)
{
    public double Lit => (1 - Math.Cos(Fraction * Math.Tau)) / 2;
    public bool Waxing => Fraction < .5;
    public string Name => ((int)Math.Floor(Fraction * 8 + .5) % 8) switch
    {
        0 => "新月", 1 => "娥眉月", 2 => "上弦月", 3 => "盈凸月",
        4 => "满月", 5 => "亏凸月", 6 => "下弦月", _ => "残月"
    };

    public static MoonPhase At(long epochSeconds)
    {
        // Leading periodic corrections to the mean Sun/Moon longitudes (degrees from J2000).
        double d = (epochSeconds - 946728000L) / 86400d;
        static double Sin(double degrees) => Math.Sin(degrees * Math.PI / 180);
        double solarAnomaly = 357.52911 + .98560028 * d;
        double lunarAnomaly = 134.963396 + 13.06499295 * d;
        double elongation = 297.850192 + 12.19074912 * d;
        double latitudeArg = 93.272095 + 13.22935024 * d;
        double angle = elongation + 6.289 * Sin(lunarAnomaly) + 1.274 * Sin(2 * elongation - lunarAnomaly)
            + .658 * Sin(2 * elongation) + .214 * Sin(2 * lunarAnomaly) - .114 * Sin(2 * latitudeArg)
            - 2.101 * Sin(solarAnomaly) - .020 * Sin(2 * solarAnomaly);
        return new(angle / 360 - Math.Floor(angle / 360));
    }
}
