using System.Text.Json;
using Microsoft.UI.Xaml;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

internal sealed class Preferences
{
    public City Current { get; set; } = Wuhan;
    public List<City> Stars { get; set; } = [];
    public ElementTheme Theme { get; set; }
    public bool Fahrenheit { get; set; }
    public bool AutoRefresh { get; set; } = true;
    public MotionQuality Quality { get; set; } = MotionQuality.Standard;
    public LightQuality Illumination { get; set; } = LightQuality.Standard;
    public bool ShowPerson { get; set; } = true;
    public bool Ambient { get; set; }
}

internal sealed class WeatherViewModel
{
    private readonly string _file;
    internal string Storage => Path.GetDirectoryName(_file)!;
    public Preferences Prefs { get; }
#if VERIFY
    public WeatherService Data { get; set; }
#else
    public WeatherService Data { get; }
#endif
    public Weather? Report { get; set; }
    public City Target { get; set; }
    public bool Favorite => Prefs.Stars.Exists(c => c.Id == Prefs.Current.Id);
    public string Unit => Prefs.Fahrenheit ? "°F" : "°C";

    public WeatherViewModel(string directory)
    {
        _file = Path.Combine(directory,"settings.json");
        Data = new WeatherService(Path.Combine(directory,"Cache"));
        Prefs = Load();
        Target = Prefs.Current;
    }

    private Preferences Load()
    {
        static bool Valid(City? city) => city is { Name.Length: > 0 and < 180, Latitude: >= -90 and <= 90, Longitude: >= -180 and <= 180 };
        try
        {
            if (File.Exists(_file) && new FileInfo(_file).Length <= 1_000_000 &&
                JsonSerializer.Deserialize<Preferences>(File.ReadAllText(_file)) is { } stored)
            {
                if (!Valid(stored.Current)) stored.Current = Wuhan;
                if (!Enum.IsDefined(stored.Theme)) stored.Theme = ElementTheme.Default;
                if (!Enum.IsDefined(stored.Quality)) stored.Quality = MotionQuality.Standard;
                if (!Enum.IsDefined(stored.Illumination)) stored.Illumination=LightQuality.Standard;
                stored.Current = PlaceIndex.Restore(stored.Current);
                stored.Stars = (stored.Stars ?? []).Where(Valid).Select(PlaceIndex.Restore).DistinctBy(c => c.Id).ToList();
                return stored;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var temp = _file + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Prefs));
            File.Move(temp, _file, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public void ToggleStar()
    {
        if (Favorite) Prefs.Stars.RemoveAll(c => c.Id == Prefs.Current.Id);
        else Prefs.Stars.Insert(0, Prefs.Current);
    }

    public string Degree(double c) => (int)Math.Round(Prefs.Fahrenheit ? c * 1.8 + 32 : c, MidpointRounding.AwayFromZero) + "°";
    public static string Weekday(DateTime t) => "周" + "日一二三四五六"[(int)t.DayOfWeek];

    public static string Icon(int code, bool day = true) => code switch
    {
        0 => day ? "sun" : "moon",
        1 or 2 => day ? "partly" : "partly-night",
        45 or 48 => "fog",
        >= 51 and <= 67 => "rain",
        >= 71 and <= 77 or 85 or 86 => "snow",
        >= 80 and <= 82 => "showers",
        >= 95 => "storm",
        _ => "cloud"
    };

    public static string Outlook(Weather w)
    {
        var next = w.Hours.Skip(1).Take(6).ToArray();
        var peak = next.MaxBy(h => h.RainChance)!;
        if (peak.RainChance >= 40)
            return $"{(peak.Time.Date == w.Time.Date ? "" : "明天 ")}{peak.Time:HH:mm} 降水概率 {peak.RainChance}%";
        if (next.All(h => h.Code is 0 or 1)) return "未来 6 小时晴到少云";
        if (next.Any(h => h.RainChance < 0)) return "未来 6 小时降水概率数据不全";
        if (peak.RainChance <= 10) return "未来 6 小时降水可能性低";
        return $"未来 6 小时最高降水概率 {peak.RainChance}%";
    }
}
