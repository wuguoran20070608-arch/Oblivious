using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Oblivious.Core;

public sealed partial class WeatherService
{
    // A small local index keeps common cities available on slow and offline connections.
    private static readonly (City Place, string Alias)[] Locations =
    [
        (new("武汉", "湖北", "中国", 30.58333, 114.26667), "wuhan"),
        (new("北京", "北京", "中国", 39.90750, 116.39723), "beijing"),
        (new("上海", "上海", "中国", 31.22222, 121.45806), "shanghai"),
        (new("广州", "广东", "中国", 23.11667, 113.25000), "guangzhou"),
        (new("深圳", "广东", "中国", 22.54554, 114.06830), "shenzhen"),
        (new("杭州", "浙江", "中国", 30.29365, 120.16142), "hangzhou"),
        (new("成都", "四川", "中国", 30.66667, 104.06667), "chengdu"),
        (new("重庆", "重庆", "中国", 29.56026, 106.55771), "chongqing"),
        (new("南京", "江苏", "中国", 32.06167, 118.77778), "nanjing"),
        (new("西安", "陕西", "中国", 34.25833, 108.92861), "xian"),
        (new("长沙", "湖南", "中国", 28.19874, 112.97087), "changsha"),
        (new("天津", "天津", "中国", 39.14222, 117.17667), "tianjin"),
        (new("香港", "", "中国", 22.27832, 114.17469), "hongkong"),
        (new("澳门", "", "中国", 22.20056, 113.54611), "macao"),
        (new("台北", "台湾", "中国", 25.04776, 121.53185), "taipei"),
        (new("哈尔滨", "黑龙江", "中国", 45.75000, 126.65000), "haerbin"),
        (new("沈阳", "辽宁", "中国", 41.79222, 123.43278), "shenyang"),
        (new("大连", "辽宁", "中国", 38.91222, 121.60222), "dalian"),
        (new("长春", "吉林", "中国", 43.88000, 125.32278), "changchun"),
        (new("郑州", "河南", "中国", 34.75778, 113.64861), "zhengzhou"),
        (new("青岛", "山东", "中国", 36.06488, 120.38042), "qingdao"),
        (new("济南", "山东", "中国", 36.66833, 116.99722), "jinan"),
        (new("苏州", "江苏", "中国", 31.30408, 120.59538), "suzhou"),
        (new("宁波", "浙江", "中国", 29.87819, 121.54945), "ningbo"),
        (new("合肥", "安徽", "中国", 31.86389, 117.28083), "hefei"),
        (new("南昌", "江西", "中国", 28.68396, 115.85306), "nanchang"),
        (new("厦门", "福建", "中国", 24.47979, 118.08187), "xiamen"),
        (new("福州", "福建", "中国", 26.06139, 119.30611), "fuzhou"),
        (new("南宁", "广西", "中国", 22.81667, 108.31667), "nanning"),
        (new("昆明", "云南", "中国", 25.03889, 102.71833), "kunming"),
        (new("贵阳", "贵州", "中国", 26.58333, 106.71667), "guiyang"),
        (new("海口", "海南", "中国", 20.04583, 110.34167), "haikou"),
        (new("三亚", "海南", "中国", 18.24306, 109.50500), "sanya"),
        (new("拉萨", "西藏", "中国", 29.65000, 91.10000), "lasa"),
        (new("西宁", "青海", "中国", 36.62554, 101.75739), "xining"),
        (new("银川", "宁夏", "中国", 38.46806, 106.27306), "yinchuan"),
        (new("兰州", "甘肃", "中国", 36.05701, 103.83987), "lanzhou"),
        (new("乌鲁木齐", "新疆", "中国", 43.80096, 87.60046), "wulumuqi"),
        (new("石家庄", "河北", "中国", 38.04139, 114.47861), "shijiazhuang"),
        (new("太原", "山西", "中国", 37.86944, 112.56028), "taiyuan"),
        (new("呼和浩特", "内蒙古", "中国", 40.81056, 111.65222), "huhehaote"),
        (new("宜昌", "湖北", "中国", 30.71444, 111.28472), "yichang"),
        (new("襄阳", "湖北", "中国", 32.04220, 112.14479), "xiangyang"),
        // Some GeoNames entries have only a traditional Chinese or local spelling.
        // Index common international destinations under both English and 简体中文.
        (new("东京", "东京都", "日本", 35.68950, 139.69171), "tokyo"),
        (new("伦敦", "英格兰", "英国", 51.50853, -0.12574), "london"),
        (new("纽约", "纽约州", "美国", 40.71427, -74.00597), "newyork"),
        (new("首尔", "", "韩国", 37.56600, 126.97840), "seoul"),
        (new("悉尼", "新南威尔士州", "澳大利亚", -33.86785, 151.20732), "sydney"),
        (new("新加坡", "", "新加坡", 1.28967, 103.85007), "singapore"),
        (new("巴黎", "法兰西岛", "法国", 48.85341, 2.34880), "paris"),
        (new("大阪", "大阪府", "日本", 34.69379, 135.50107), "osaka"),
        (new("洛杉矶", "加州", "美国", 34.05223, -118.24368), "losangeles"),
        (new("柏林", "柏林", "德国", 52.52437, 13.41053), "berlin"),
        (new("曼谷", "曼谷", "泰国", 13.75398, 100.50144), "bangkok"),
        (new("莫斯科", "", "俄罗斯", 55.75204, 37.61781), "moscow"),
        (new("旧金山", "加州", "美国", 37.77493, -122.41942), "sanfrancisco"),
        (new("多伦多", "安大略", "加拿大", 43.65333, -79.38389), "toronto"),
        (new("墨尔本", "维多利亚州", "澳大利亚", -37.81400, 144.96332), "melbourne"),
        (new("迪拜", "", "阿联酋", 25.07725, 55.30927), "dubai"),
        (new("苏黎世", "苏黎世州", "瑞士", 47.36667, 8.55000), "zurich"),
        (new("温哥华", "不列颠哥伦比亚", "加拿大", 49.24966, -123.11934), "vancouver"),
        (new("奥克兰", "奥克兰大区", "新西兰", -36.84853, 174.76349), "auckland"),
        (new("西雅图", "华盛顿州", "美国", 47.60621, -122.33207), "seattle"),
        (new("波士顿", "马萨诸塞州", "美国", 42.35843, -71.05977), "boston")
    ];

    public static City Wuhan => Locations[0].Place;
    public static IReadOnlyList<City> Popular { get; } =
        Array.AsReadOnly(Locations.Take(12).Select(x => x.Place).ToArray());

    public async Task<City[]> SearchAsync(string query, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        string name = query.Trim().Replace('，', ',');
        if (name.Length == 0) return Popular.ToArray();
        if (name.Length > 100) return [];
        string original = name;
        if (name.Length >= 3 && name.EndsWith('市')) name = name[..^1];
        var alias = name.Replace("'", "").Replace(" ", "");
        if (alias.Length == 0) return [];
        // A city such as 苏州 must remain selectable even if a landmark contains its name.
        var exact = Locations.Skip(Popular.Count).FirstOrDefault(x => x.Place.Name == name ||
            x.Alias.Equals(alias, StringComparison.OrdinalIgnoreCase)).Place;
        if (exact != null) return [exact];
        var domestic = PlaceIndex.Search(original);
        if (domestic.Length != 0 && (alias.Length > 1 || domestic.Any(c => c.Name == name)))
            return domestic;
        var local = Locations.Where(x => x.Place.Name.Contains(name, StringComparison.Ordinal)
            || x.Alias.StartsWith(alias, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.Place.Name == name || x.Alias.Equals(alias, StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Place).Take(10).ToArray();
        if (name.Length == 1 || local.Any(c => c.Name == name)) return local;

        string url = "https://geocoding-api.open-meteo.com/v1/search?language=zh&count=10&name="
            + Uri.EscapeDataString(name);
        try
        {
            byte[] body = await _http.GetByteArrayAsync(url, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(body);
            var found = local.ToList();
            if (doc.RootElement.TryGetProperty("results", out var results))
            {
                foreach (var item in results.EnumerateArray())
                {
                    string? resultName = item.GetProperty("name").GetString();
                    if (string.IsNullOrWhiteSpace(resultName)) continue;
                    var city = new City(resultName,
                        item.TryGetProperty("admin1", out var region) ? region.GetString() ?? "" : "",
                        item.TryGetProperty("country", out var country) ? country.GetString() ?? "" : "",
                        item.GetProperty("latitude").GetDouble(), item.GetProperty("longitude").GetDouble());
                    if (city.Latitude is < -90 or > 90 || city.Longitude is < -180 or > 180) continue;
                    if (!found.Any(c => c.Key == city.Key || (c.Name == city.Name
                        && Math.Abs(c.Latitude - city.Latitude) < .08 && Math.Abs(c.Longitude - city.Longitude) < .08)))
                        found.Add(city);
                }
            }
            return found.Take(10).ToArray();
        }
        catch (Exception ex) when (IsServiceError(ex))
        {
            ct.ThrowIfCancellationRequested();
            if (local.Length > 0) return local;
            throw new HttpRequestException("无法查询城市，请检查网络后重试。", ex);
        }
    }
}
