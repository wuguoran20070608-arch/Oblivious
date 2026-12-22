using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace Oblivious.Core;

public sealed record City(string Name, string Region, string Country, double Latitude, double Longitude, string? DistrictCode = null)
{
    // Coordinate keys survive language switches and only contain filename-safe characters.
    [JsonIgnore]
    public string Key => FormattableString.Invariant($"{Latitude:F5}_{Longitude:F5}");

    [JsonIgnore]
    public string Id => DistrictCode is { Length: 6 } code && code.All(char.IsAsciiDigit)
        ? "cn-" + code : Key;

    [JsonIgnore]
    public string Label => string.Join(" · ", new[] { Name, Region, Country }
        .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));

    public override string ToString() => Label;
}

// DateTimes are wall-clock values in the selected city's time zone. FetchedAt is UTC.
// All temperatures use °C, speed km/h, pressure hPa, precipitation mm and probabilities %.
public sealed record Hour(DateTime Time, double Temperature, int Code, bool IsDay,
    int RainChance, double WindSpeed)
{
    // Instant distinguishes repeated civil hours. Precipitation is liquid-water equivalent
    // in mm for the interval ending here. A negative probability means unavailable.
    public long Instant { get; init; }
    public double Apparent { get; init; } = double.NaN;
    public double Precipitation { get; init; } = double.NaN;
    public double Snowfall { get; init; } = double.NaN; // cm
    public double Rain { get; init; } = double.NaN; // rain and showers, mm
    public double WindFrom { get; init; } = double.NaN;
    public double Gust { get; init; } = double.NaN;
    public double Humidity { get; init; } = double.NaN;
    public double DewPoint { get; init; } = double.NaN;
    public double Cloud { get; init; } = double.NaN;
    public double Pressure { get; init; } = double.NaN;
    public double Uv { get; init; } = double.NaN;
    public double VisibilityKm { get; init; } = double.NaN;
}

public sealed record Day(DateTime Date, double High, double Low, int Code, int RainChance,
    DateTime? Sunrise, DateTime? Sunset)
{
    public double TotalMm { get; init; } = double.NaN;
    public long? SunriseInstant { get; init; }
    public long? SunsetInstant { get; init; }
}

public sealed record Weather(
    City City, DateTime Time, double Temperature, double FeelsLike, int Code, bool IsDay,
    double WindSpeed, int WindDirection, int Humidity, double Pressure, double VisibilityKm,
    double Uv, double Precipitation, Hour[] Hours, Day[] Days, DateTimeOffset FetchedAt,
    bool IsCached, string TimeZone)
{
    // The rest of the dashboard relies on Hours[0] being current and Days[0] being today.
    public ForecastTimeline? Timeline { get; init; }
    // Hours are in the city's civil time. Looking up a timestamp is robust on DST change days.
    public int MorningIndex => Array.FindIndex(Hours,h=>h.Time.Date==Time.Date.AddDays(1) && h.Time.Hour==8);
    public string DateTag(DateTime instant)
    {
        int offset=(instant.Date-Time.Date).Days;
        return IsCached ? instant.ToString("M/d") : offset switch
        {
            0=>"", 1=>"明天", 2=>"后天", _=>instant.ToString("M/d")
        };
    }
    public bool HasFeels => double.IsFinite(FeelsLike);
    public bool HasWind => double.IsFinite(WindSpeed);
    public bool HasDirection => WindDirection is >=0 and <=360;
}
