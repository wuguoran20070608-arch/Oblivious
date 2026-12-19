using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace Oblivious.Core;

public sealed record City(string Name, string Region, string Country, double Latitude, double Longitude)
{
    // Coordinate keys survive language switches and only contain filename-safe characters.
    [JsonIgnore]
    public string Key => FormattableString.Invariant($"{Latitude:F5}_{Longitude:F5}");

    [JsonIgnore]
    public string Label => string.Join(" · ", new[] { Name, Region, Country }
        .Where(s => !string.IsNullOrWhiteSpace(s)).Distinct(StringComparer.OrdinalIgnoreCase));

    public override string ToString() => Label;
}

// DateTimes are wall-clock values in the selected city's time zone. FetchedAt is UTC.
// All temperatures use °C, speed km/h, pressure hPa, precipitation mm and probabilities %.
public sealed record Hour(DateTime Time, double Temperature, int Code, bool IsDay,
    int RainChance, double WindSpeed);

public sealed record Day(DateTime Date, double High, double Low, int Code, int RainChance,
    DateTime? Sunrise, DateTime? Sunset);

public sealed record Weather(
    City City, DateTime Time, double Temperature, double FeelsLike, int Code, bool IsDay,
    double WindSpeed, int WindDirection, int Humidity, double Pressure, double VisibilityKm,
    double Uv, double Precipitation, Hour[] Hours, Day[] Days, DateTimeOffset FetchedAt,
    bool IsCached, string TimeZone)
{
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
