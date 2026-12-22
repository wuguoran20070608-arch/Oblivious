using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Oblivious.Core;

/// <summary>
/// Open-Meteo model data, CC BY 4.0. Free endpoint for non-commercial use.
/// https://open-meteo.com/en/docs · https://open-meteo.com/en/docs/geocoding-api
/// </summary>
public sealed partial class WeatherService
{
    private static readonly HttpClient SharedClient = new(new SocketsHttpHandler
    {
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    {
        Timeout = TimeSpan.FromSeconds(12),
        MaxResponseContentBufferSize = 1024 * 1024
    };
    private readonly string _cacheDirectory;
    private readonly HttpClient _http;
    internal ForecastCooldown Cooldown { get; } = new(TimeProvider.System);

    public WeatherService(string cacheDirectory) : this(cacheDirectory, SharedClient) { }

    internal WeatherService(string cacheDirectory, HttpClient http)
    {
        _cacheDirectory = cacheDirectory;
        _http = http;
    }

    public Task<Weather> GetAsync(City city, CancellationToken ct = default) => GetAsync(city, ct, null);

    // Only reuse the validated response read by this request, never a previous location.
    internal async Task<Weather> GetAsync(City city, CancellationToken ct, Weather? alreadyRead)
    {
        ct.ThrowIfCancellationRequested();
        var url = FormattableString.Invariant(
            $"https://api.open-meteo.com/v1/forecast?latitude={city.Latitude:F5}&longitude={city.Longitude:F5}")
            + "&current=temperature_2m,apparent_temperature,weather_code,is_day,wind_speed_10m,wind_direction_10m,relative_humidity_2m,pressure_msl,visibility,uv_index,precipitation,wind_gusts_10m,cloud_cover,dew_point_2m"
            + "&hourly=temperature_2m,weather_code,is_day,precipitation_probability,wind_speed_10m"
            + ",apparent_temperature,precipitation,rain,showers,snowfall,wind_direction_10m,wind_gusts_10m,relative_humidity_2m,dew_point_2m,cloud_cover,pressure_msl,uv_index,visibility"
            + "&daily=temperature_2m_max,temperature_2m_min,weather_code,precipitation_probability_max,sunrise,sunset,precipitation_sum"
            + "&minutely_15=precipitation,rain,showers,snowfall&forecast_minutely_15=20"
            + "&timezone=auto&past_days=1&forecast_days=10&timeformat=unixtime";
        try
        {
            Cooldown.Check();
            using var response = await _http.GetAsync(url, ct).ConfigureAwait(false);
            Cooldown.Observe(response);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            var weather = Parse(body, city, DateTimeOffset.UtcNow, false);
            ct.ThrowIfCancellationRequested();
            await WriteCacheAsync(city, body, ct).ConfigureAwait(false);
            return weather;
        }
        catch (Exception ex) when (IsServiceError(ex))
        {
            ct.ThrowIfCancellationRequested();
            if (alreadyRead is { IsCached: true } && alreadyRead.City == city) return alreadyRead;
            return await ReadCacheAsync(city, ct).ConfigureAwait(false)
                ?? throw new HttpRequestException("无法获取天气，请检查网络后重试。", ex);
        }
    }

    // Cache only validated provider responses and decode them identically to network data.
    private string CachePath(City city, int version = 2) => Path.Combine(_cacheDirectory, $"forecast-v{version}-{city.Key}.json");

    public async Task<Weather?> ReadCacheAsync(City city, CancellationToken ct = default) =>
        await ReadVersionAsync(city, 2, ct).ConfigureAwait(false) ??
        await ReadVersionAsync(city, 1, ct).ConfigureAwait(false);

    private async Task<Weather?> ReadVersionAsync(City city, int version, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var file = new FileInfo(CachePath(city, version));
            if (!file.Exists || file.Length is <= 0 or > 1024 * 1024) return null;
            var fetched = new DateTimeOffset(file.LastWriteTimeUtc);
            var body = await File.ReadAllBytesAsync(file.FullName, ct).ConfigureAwait(false);
            return Parse(body, city, fetched, true);
        }
        catch (Exception ex) when (IsServiceError(ex) || ex is UnauthorizedAccessException or NotSupportedException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }

    private async Task WriteCacheAsync(City city, byte[] body, CancellationToken ct)
    {
        var target = CachePath(city);
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(_cacheDirectory);
            await File.WriteAllBytesAsync(temp, body, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            File.Move(temp, target, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Read-only profile or transient file conflict: keep the live result usable.
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static bool IsServiceError(Exception ex) =>
        ex is HttpRequestException or OperationCanceledException or JsonException or IOException
            or KeyNotFoundException or InvalidOperationException or FormatException
            or ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException;

    internal static Weather Parse(byte[] body, City city, DateTimeOffset fetched, bool cached)
    {
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var current = root.GetProperty("current");
        var hourly = root.GetProperty("hourly");
        var daily = root.GetProperty("daily");
        var zone = root.GetProperty("timezone").GetString() ?? throw new JsonException();
        var offset = TimeSpan.FromSeconds(root.GetProperty("utc_offset_seconds").GetInt32());
        if (string.IsNullOrWhiteSpace(zone) || zone.Length > 255 || zone.Contains('\0') ||
            offset.TotalHours is < -14 or > 14 || offset.Seconds != 0)
            throw new JsonException("时区或 UTC 偏移无效。");
        TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var timeZone);
        DateTime Local(long seconds)
        {
            var instant = DateTimeOffset.FromUnixTimeSeconds(seconds);
            return timeZone == null
                ? instant.ToOffset(offset).DateTime
                : TimeZoneInfo.ConvertTime(instant, timeZone).DateTime;
        }
        static double Number(JsonElement group, string key, int index = -1)
        {
            if (!group.TryGetProperty(key, out var value)) return double.NaN;
            if (index >= 0)
            {
                if (value.ValueKind != JsonValueKind.Array || index >= value.GetArrayLength()) return double.NaN;
                value = value[index];
            }
            return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double n) && double.IsFinite(n)
                ? n : double.NaN;
        }
        static int Percent(double n) => double.IsNaN(n) ? -1 :
            n is >= 0 and <= 100 ? (int)Math.Round(n) : throw new JsonException("百分比越界。");
        static double Valid(double n, double upper = double.MaxValue) =>
            n >= 0 && n <= upper ? n : double.NaN;
        static double RainMm(JsonElement group, int i)
        {
            double rain = Valid(Number(group, "rain", i)), showers = Valid(Number(group, "showers", i));
            return double.IsFinite(rain) && double.IsFinite(showers) ? rain + showers :
                double.IsFinite(rain) ? rain : showers;
        }

        double Observation(string key) => Number(current, key);
        long now = current.GetProperty("time").GetInt64();
        var times = hourly.GetProperty("time");
        int length = times.GetArrayLength();
        if (length is < 24 or > 744) throw new JsonException("预报长度无效。");
        int start = 0;
        while (start + 1 < length && times[start + 1].GetInt64() <= now) start++;
        if (start + 24 > length || now - times[start].GetInt64() is < 0 or >= 3600)
            throw new JsonException("逐小时数据不完整。");

        var timeline = new Hour[length];
        for (int i = 0; i < length; i++)
        {
            long instant = times[i].GetInt64();
            if (i > 0 && instant - timeline[i - 1].Instant != 3600)
                throw new JsonException("逐小时时间不连续。");
            double Sample(string key) => i == start && current.TryGetProperty(key, out _)
                ? Observation(key) : Number(hourly, key, i);
            double temperature = Sample("temperature_2m"), code = Sample("weather_code"), day = Sample("is_day");
            if (i >= start && i < start + 24 && (!double.IsFinite(temperature) || !double.IsFinite(code) || day is not (0 or 1)))
                throw new JsonException("缺少必要的天气数据。");
            timeline[i] = new Hour(Local(instant), temperature, double.IsFinite(code) ? (int)code : -1, day == 1,
                Percent(Number(hourly, "precipitation_probability", i)),
                Valid(i == start ? Observation("wind_speed_10m") : Sample("wind_speed_10m")))
            {
                Instant = instant,
                Apparent = Sample("apparent_temperature"),
                // Current precipitation is a 15-minute reading. Never substitute it for an hourly amount.
                Precipitation = Valid(Number(hourly, "precipitation", i)),
                Snowfall = Valid(Number(hourly, "snowfall", i)),
                Rain = RainMm(hourly, i),
                WindFrom = Valid(Sample("wind_direction_10m"), 360),
                Gust = Valid(Sample("wind_gusts_10m")),
                Humidity = Valid(Sample("relative_humidity_2m"), 100),
                DewPoint = Sample("dew_point_2m"),
                Cloud = Valid(Sample("cloud_cover"), 100),
                Pressure = Valid(Sample("pressure_msl")),
                Uv = Valid(Sample("uv_index")),
                VisibilityKm = Valid(Sample("visibility")) / 1000
            };
        }
        var hours = timeline.Skip(start).Take(48).TakeWhile(h => double.IsFinite(h.Temperature) && h.Code >= 0).ToArray();

        // Preserve the provider's daily calendar keys. Convert sunrise/sunset instants with real DST.
        DateTime today = Local(now).Date;
        var dayTimes = daily.GetProperty("time");
        if (dayTimes.GetArrayLength() is < 7 or > 366) throw new JsonException("逐日数据长度无效。");
        var allDays = new List<Day>(dayTimes.GetArrayLength());
        for (int i = 0; i < dayTimes.GetArrayLength(); i++)
        {
            long midnight = dayTimes[i].GetInt64();
            // The provider may use a fixed offset for its daily keys or emit actual local midnight.
            // The nearest civil midnight handles both, including 23:00 on an autumn DST boundary.
            var date = Local(midnight).AddHours(12).Date;
            long? Solar(string name) => Number(daily, name, i) is > 0 and var tick ? (long)tick : null;
            var rise = Solar("sunrise");
            var set = Solar("sunset");
            if (rise == midnight && set - midnight is 0 or 86400) rise = set = null;
            double high = Number(daily, "temperature_2m_max", i), low = Number(daily, "temperature_2m_min", i);
            double code = Number(daily, "weather_code", i);
            if (date >= today && date < today.AddDays(7) &&
                (!double.IsFinite(high) || !double.IsFinite(low) || high < low || !double.IsFinite(code)))
                throw new JsonException("七日预报不完整。");
            allDays.Add(new Day(date, high, low, double.IsFinite(code) ? (int)code : -1,
                Percent(Number(daily, "precipitation_probability_max", i)),
                rise.HasValue ? Local(rise.Value) : null, set.HasValue ? Local(set.Value) : null)
            {
                TotalMm = Valid(Number(daily, "precipitation_sum", i)),
                SunriseInstant = rise, SunsetInstant = set
            });
        }
        var days = allDays.Where(d => d.Date >= today).Take(7).ToArray();
        if (days.Length != 7 || days.Where((day, i) => day.Date != today.AddDays(i)).Any())
            throw new JsonException("七日日期不连续。");

        // Only display a four-hour view if the response contains the full 16 consecutive intervals.
        var quarters = new List<QuarterHour>();
        if (root.TryGetProperty("minutely_15", out var fine) && fine.ValueKind == JsonValueKind.Object &&
            fine.TryGetProperty("time", out var fineTimes) && fineTimes.ValueKind == JsonValueKind.Array)
        {
            for (int i = 0; i < fineTimes.GetArrayLength() && quarters.Count < 16; ++i)
            {
                if (fineTimes[i].ValueKind != JsonValueKind.Number || !fineTimes[i].TryGetInt64(out long t)) break;
                if (t <= now) continue;
                if (t - (quarters.Count == 0 ? now : quarters[^1].Instant) != 900) break;
                quarters.Add(new(t, Local(t), Valid(Number(fine, "precipitation", i)),
                    RainMm(fine, i), Valid(Number(fine, "snowfall", i))));
            }
        }
        var first = hours[0];
        double direction = Observation("wind_direction_10m");
        int humidity = Percent(Observation("relative_humidity_2m"));
        if (humidity < 0 || !double.IsFinite(Observation("pressure_msl"))) throw new JsonException("当前实况不完整。");
        return new Weather(city, Local(now), first.Temperature, Observation("apparent_temperature"),
            first.Code, first.IsDay, first.WindSpeed, direction is >= 0 and <= 360 ? (int)Math.Round(direction) : -1,
            humidity, Observation("pressure_msl"), Observation("visibility") / 1000, Observation("uv_index"),
            Observation("precipitation"), hours, days, fetched, cached, zone)
        {
            Timeline = new ForecastTimeline(timeline, start, allDays.ToArray(),
                quarters.Count == 16 && quarters.Any(q => double.IsFinite(q.Amount)) ? quarters.ToArray() : [])
        };
    }

    public static string Describe(int code) => code switch
    {
        0 => "晴", 1 => "少云", 2 => "多云", 3 => "阴",
        45 => "雾", 48 => "雾凇",
        51 => "毛毛雨", 53 => "细雨", 55 => "密集细雨", 56 or 57 => "冻毛毛雨",
        61 => "小雨", 63 => "中雨", 65 => "大雨", 66 or 67 => "冻雨",
        71 => "小雪", 73 => "中雪", 75 => "大雪", 77 => "米雪",
        80 => "小阵雨", 81 => "阵雨", 82 => "强阵雨", 85 => "阵雪", 86 => "强阵雪",
        95 => "雷雨", 97 => "强雷雨", 96 or 99 => "雷雨伴冰雹",
        _ => "未知"
    };

    public static string Direction(int degrees) => ((degrees % 360 + 360 + 22) % 360 / 45) switch
    {
        0 => "北风", 1 => "东北风", 2 => "东风", 3 => "东南风",
        4 => "南风", 5 => "西南风", 6 => "西风", _ => "西北风"
    };
}
