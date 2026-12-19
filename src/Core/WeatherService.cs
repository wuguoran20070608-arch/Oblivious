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

    public WeatherService(string cacheDirectory) : this(cacheDirectory, SharedClient) { }

    internal WeatherService(string cacheDirectory, HttpClient http)
    {
        _cacheDirectory = cacheDirectory;
        _http = http;
    }

    public async Task<Weather> GetAsync(City city, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var url = FormattableString.Invariant(
            $"https://api.open-meteo.com/v1/forecast?latitude={city.Latitude:F5}&longitude={city.Longitude:F5}")
            + "&current=temperature_2m,apparent_temperature,weather_code,is_day,wind_speed_10m,wind_direction_10m,relative_humidity_2m,pressure_msl,visibility,uv_index,precipitation"
            + "&hourly=temperature_2m,weather_code,is_day,precipitation_probability,wind_speed_10m"
            + "&daily=temperature_2m_max,temperature_2m_min,weather_code,precipitation_probability_max,sunrise,sunset"
            + "&timezone=auto&forecast_days=7&timeformat=unixtime";
        try
        {
            var body = await _http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
            var weather = Parse(body, city, DateTimeOffset.UtcNow, false);
            ct.ThrowIfCancellationRequested();
            await WriteCacheAsync(city, body, ct).ConfigureAwait(false);
            return weather;
        }
        catch (Exception ex) when (IsServiceError(ex))
        {
            ct.ThrowIfCancellationRequested();
            return await ReadCacheAsync(city, ct).ConfigureAwait(false)
                ?? throw new HttpRequestException("无法获取天气，请检查网络后重试。", ex);
        }
    }

    // Cache only validated provider responses and decode them identically to network data.
    private string CachePath(City city) => Path.Combine(_cacheDirectory, $"forecast-v1-{city.Key}.json");

    public async Task<Weather?> ReadCacheAsync(City city, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var file = new FileInfo(CachePath(city));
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
        if (offset.TotalHours is < -14 or > 14) throw new JsonException();
        TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var timeZone);
        DateTime Local(long seconds)
        {
            var instant = DateTimeOffset.FromUnixTimeSeconds(seconds);
            return timeZone == null
                ? instant.ToOffset(offset).DateTime
                : TimeZoneInfo.ConvertTime(instant, timeZone).DateTime;
        }
        static double Read(JsonElement value)
        {
            var number = value.GetDouble();
            return double.IsFinite(number) ? number : throw new JsonException();
        }
        // A missing current observation must not appear as a measured zero.
        double Observation(string key) => current.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number
            ? Read(v) : double.NaN;
        static int Percent(JsonElement value)
        {
            int number = value.GetInt32();
            return number is >= 0 and <= 100 ? number : throw new JsonException();
        }
        long now = current.GetProperty("time").GetInt64();
        var hourlyTimes = hourly.GetProperty("time");
        int start = 0;
        while (start + 1 < hourlyTimes.GetArrayLength() && hourlyTimes[start + 1].GetInt64() <= now)
            start++;
        if (start + 24 > hourlyTimes.GetArrayLength() || now - hourlyTimes[start].GetInt64() is < 0 or >= 3600)
            throw new JsonException("逐小时数据不完整。");

        // The seven-day payload already contains the second morning. Accept legacy 24h data too.
        var hours = new Hour[Math.Min(48,hourlyTimes.GetArrayLength()-start)];
        for (int i = 0; i < hours.Length; i++)
        {
            int n = start + i;
            JsonElement Sample(string key) => i == 0 ? current.GetProperty(key) : hourly.GetProperty(key)[n];
            try
            {
                if(i>0 && hourlyTimes[n].GetInt64()-hourlyTimes[n-1].GetInt64()!=3600)
                    throw new JsonException("逐小时时间不连续。");
                double wind=i==0 ? Observation("wind_speed_10m") :
                    Sample("wind_speed_10m").ValueKind==JsonValueKind.Null ? double.NaN : Read(Sample("wind_speed_10m"));
                hours[i] = new Hour(Local(hourlyTimes[n].GetInt64()), Read(Sample("temperature_2m")),
                    Sample("weather_code").GetInt32(), Sample("is_day").GetInt32() == 1,
                    Percent(hourly.GetProperty("precipitation_probability")[n]), wind);
            }
            catch(Exception e) when(i>=24 && IsServiceError(e))
            {
                Array.Resize(ref hours,i);
                break;
            }
        }

        var days = new Day[7];
        for (int i = 0; i < days.Length; i++)
        {
            // The provider groups daily values by a constant offset. Preserve those
            // calendar dates while converting individual sunrise/sunset times with DST.
            long midnight = daily.GetProperty("time")[i].GetInt64();
            var date = DateTimeOffset.FromUnixTimeSeconds(midnight).ToOffset(offset).Date;
            var rise = daily.GetProperty("sunrise")[i];
            var set = daily.GetProperty("sunset")[i];
            // Polar night and midnight sun are encoded as zero or 24 hours of daylight.
            // Do not present these synthetic day boundaries as actual sunrise/sunset events.
            bool polar = rise.ValueKind == JsonValueKind.Number && set.ValueKind == JsonValueKind.Number
                && rise.GetInt64() == midnight && set.GetInt64() - midnight is 0 or 86400;
            days[i] = new Day(date, Read(daily.GetProperty("temperature_2m_max")[i]),
                Read(daily.GetProperty("temperature_2m_min")[i]), daily.GetProperty("weather_code")[i].GetInt32(),
                Percent(daily.GetProperty("precipitation_probability_max")[i]),
                polar || rise.ValueKind == JsonValueKind.Null ? null : Local(rise.GetInt64()),
                polar || set.ValueKind == JsonValueKind.Null ? null : Local(set.GetInt64()));
        }

        var first = hours[0];
        double direction = Observation("wind_direction_10m");
        return new Weather(city, Local(now), first.Temperature, Observation("apparent_temperature"),
            first.Code, first.IsDay, first.WindSpeed, direction is >= 0 and <= 360 ? (int)Math.Round(direction) : -1,
            Percent(current.GetProperty("relative_humidity_2m")), Read(current.GetProperty("pressure_msl")),
            Observation("visibility") / 1000, Observation("uv_index"),
            Observation("precipitation"), hours, days, fetched, cached, zone);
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
