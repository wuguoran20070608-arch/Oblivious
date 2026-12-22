using System.Globalization;
using System.Text.Json;

namespace Oblivious.Core;

// Public coordinates describe an area, never the device. Only the six-digit code comes from
// settings, and only a matching entry in the bundled directory can select a local asset.
internal sealed record PlaceEntry(string Code, City City, string Parent, string District, string Pinyin,
    string Landmark, float Horizon, float Focus, string[] Terms)
{
    internal bool Uncalibrated { get; init; }
    public StagePlan? Plan => Uncalibrated ? null : StagePlan.Find(Code);
    public bool WholeCity => District.Length == 0;
    public string ImageFile => Path.Combine(PlaceIndex.Folder, Code + ".jpg");

    // Use the same projection for the XAML image, Win2D lights and expansion animation.
    // In narrow windows move the landmark right, out from behind the traveler and readings.
    public double Left(double width, double span)
    {
        double anchor = .764 + .101 * Math.Clamp((805 - width) / 332, 0, 1);
        return Math.Clamp(width * anchor - span * Focus, width - span, 0);
    }
}

internal sealed record DistrictShape(string Code, string Name, double Lon, double Lat, int[][] Rings)
{
    private const double Scale = 100000;
    private readonly (double West, double East, double South, double North) bounds = Bounds(Rings);

    // Validate and measure each path in one pass, before using any coordinate for a fix.
    private static (double, double, double, double) Bounds(int[][] rings)
    {
        int west = int.MaxValue, east = int.MinValue, south = int.MaxValue, north = int.MinValue;
        if (rings.Length == 0) throw new JsonException();
        foreach (var path in rings)
        {
            if (path.Length < 6 || path.Length % 2 != 0) throw new JsonException();
            for (int i = 0; i < path.Length; i += 2)
            {
                int x = path[i], y = path[i+1];
                if (x is < -18_000_000 or > 18_000_000 || y is < -9_000_000 or > 9_000_000)
                    throw new JsonException();
                west = Math.Min(west,x); east = Math.Max(east,x);
                south = Math.Min(south,y); north = Math.Max(north,y);
            }
        }
        return (west/Scale, east/Scale, south/Scale, north/Scale);
    }

    // Ring parity handles holes, islands and disconnected components alike. Compute distance
    // in a tangent plane centred on the fix. A conservative margin absorbs simplification error.
    public (bool Inside, bool Near) Test(double lon, double lat, double radius)
    {
        var (west, east, south, north) = bounds;
        double xScale = 111320 * Math.Cos(lat * Math.PI / 180), yScale = 110574;
        if ((west-lon)*xScale > radius || (lon-east)*xScale > radius ||
            (south-lat)*yScale > radius || (lat-north)*yScale > radius) return default;
        bool inside = false, near = false;
        foreach (var ring in Rings)
        {
            double ax = (ring[^2] / Scale - lon)*xScale, ay = (ring[^1] / Scale - lat)*yScale;
            for (int i = 0; i < ring.Length; i += 2)
            {
                double bx = (ring[i] / Scale - lon)*xScale, by = (ring[i+1] / Scale - lat)*yScale;
                double dx = bx-ax, dy = by-ay;
                if ((ay>0) != (by>0) && ax - ay*dx/dy > 0) inside = !inside;
                if (!near)
                {
                    double u = Math.Clamp(-(ax*dx + ay*dy)/Math.Max(1e-10, dx*dx + dy*dy), 0, 1);
                    double x = ax + dx*u, y = ay + dy*u;
                    near = x*x + y*y <= radius*radius;
                }
                ax = bx; ay = by;
            }
        }
        return (inside, near);
    }
}

internal enum FixSource { Measured, Approximate, NotCurrent }
internal enum LocationOutcome
{
    Unavailable, Denied, TimedOut, Invalid, IndexUnavailable, OutsideCoverage, UnknownCity,
    District, DistrictChoices, CityChoices
}

// Only public directory entries leave the matcher. Device coordinates never become a City.
internal sealed record AreaMatch(LocationOutcome Outcome, City? Certain, City[] Candidates, City[] Cities, bool Coarse)
{
    public static AreaMatch Failure(LocationOutcome outcome) =>
        new(outcome, null, [], [], outcome == LocationOutcome.UnknownCity);
}

internal static class PlaceIndex
{
    // Cross-check the release catalogue, even if both files lost the same district.
    internal const int BundledDistrictCount = 184;
    internal static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Assets", "Places");
    private sealed record DirectoryData(PlaceEntry[] Entries, Dictionary<string, DistrictShape> Shapes, bool Complete = false)
    {
        public Dictionary<string, PlaceEntry> ById { get; } = Entries.ToDictionary(e => e.City.Id);
        // A missing neighbour could turn a boundary ambiguity into a false positive.
        public bool CanLocate { get; } = Complete && Shapes.Count == BundledDistrictCount &&
            Entries.Count(e => !e.WholeCity) == Shapes.Count &&
            WeatherService.Popular.All(city => Entries.Any(e => e.WholeCity && e.Parent == city.Name) &&
                Entries.Any(e => !e.WholeCity && e.Parent == city.Name));
    }
    private static readonly Lazy<DirectoryData> Directory = new(Read);
    public static IReadOnlyList<PlaceEntry> All => Directory.Value.Entries;
    public static IReadOnlyDictionary<string,DistrictShape> Boundaries => Directory.Value.Shapes;

    private static DirectoryData Read()
    {
        try
        {
            using var stream = File.OpenRead(Path.Combine(Folder, "districts.json"));
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true, MaxDepth = 10 };
            var records = JsonSerializer.Deserialize<DistrictShape[]>(stream, options) ?? [];
            if (records.Any(s => !double.IsFinite(s.Lat) || !double.IsFinite(s.Lon) ||
                Math.Abs(s.Lat) > 90 || Math.Abs(s.Lon) > 180))
                return new([], new());
            var shapes = records.ToDictionary(s => s.Code);
            var entries = new List<PlaceEntry>();
            int rows = 0;
            foreach (var line in File.ReadLines(Path.Combine(Folder, "places.tsv")).Skip(1))
            {
                rows++;
                var c = line.Split('\t');
                if (c.Length != 8 || c[0].Length != 6 || !c[0].All(char.IsAsciiDigit)) continue;
                var parent = WeatherService.Popular.FirstOrDefault(city => city.Name == c[1]);
                if (parent == null) continue;
                var city = parent;
                if (c[2].Length > 0)
                {
                    if (!shapes.TryGetValue(c[0], out var shape) || shape.Name != c[2]) continue;
                    city = new City(parent.Name + " · " + c[2], parent.Region, parent.Country,
                        shape.Lat, shape.Lon, c[0]);
                }
                var words = new List<string> { c[2].Length > 0 ? c[2] : c[1], c[3], c[4] };
                words.AddRange(c[7].Split('|', StringSplitOptions.RemoveEmptyEntries));
                if (c[2].Length > 1 && "区县市".Contains(c[2][^1]))
                {
                    words.Add(c[2][..^1]);
                    string type = c[2][^1] switch { '区' => "qu", '县' => "xian", _ => "shi" };
                    if (!c[3].EndsWith(type, StringComparison.Ordinal)) words.Add(c[3] + type);
                }
                else if (c[2].Length == 0) words.Add(c[3] + "shi");
                entries.Add(new PlaceEntry(c[0], city, parent.Name, c[2], c[3], c[4],
                    float.Parse(c[5], CultureInfo.InvariantCulture)/100,
                    float.Parse(c[6], CultureInfo.InvariantCulture)/100,
                    words.Select(Normalize).Where(t => t.Length > 0).Distinct().ToArray()));
            }
            return new(entries.ToArray(), shapes, entries.Count == rows);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
            InvalidOperationException or ArgumentException or FormatException or NullReferenceException or IndexOutOfRangeException)
        {
            // An incomplete portable folder still supports the original city search and landscapes.
            return new([], new());
        }
    }

    public static City Restore(City city)
    {
        // A 3.0 client may have re-saved this shared preference without DistrictCode.
        if (city.DistrictCode == null && !city.Name.Contains('·')) return city;
        return All.FirstOrDefault(e => !e.WholeCity && (e.Code == city.DistrictCode ||
            (city.DistrictCode == null && e.City.Name == city.Name && e.City.Key == city.Key)))?.City ?? city;
    }

    public static PlaceEntry? For(City city) => Directory.Value.ById.GetValueOrDefault(city.Id);
    public static PlaceEntry? CityEntry(string name) => All.FirstOrDefault(e => e.WholeCity && e.Parent == name);
    public static IEnumerable<PlaceEntry> Children(string name) => All.Where(e => !e.WholeCity && e.Parent == name);

    internal static string Normalize(string query) => string.Concat(query.Where(c =>
        !char.IsWhiteSpace(c) && !"·•',，-./’".Contains(c))).ToLowerInvariant();

    private static string LocalQuery(string query)
    {
        var q = Normalize(query);
        foreach (var city in WeatherService.Popular)
        {
            if (city.Region == city.Name || !q.StartsWith(city.Region, StringComparison.Ordinal)) continue;
            var tail = q[city.Region.Length..];
            if (tail.StartsWith('省')) tail = tail[1..];
            if (tail.StartsWith(city.Name, StringComparison.Ordinal)) return tail;
        }
        return q;
    }

    public static City[] Search(string query)
    {
        string q = LocalQuery(query);
        if (q.Length == 0) return [];
        var hits = new List<(int Rank, City Place)>();
        foreach (var parent in All.Where(e => e.WholeCity))
        {
            bool exactCity = q == parent.Parent || q == parent.Parent + "市" || q == parent.Pinyin ||
                q == parent.Pinyin + "shi";
            bool cityPrefix = parent.Parent.StartsWith(q, StringComparison.Ordinal) ||
                parent.Pinyin.StartsWith(q, StringComparison.Ordinal);
            if (exactCity || cityPrefix || parent.Terms.Contains(q))
                hits.Add((exactCity ? 0 : cityPrefix ? 2 : 1, parent.City));
            string suffix = q.StartsWith(parent.Parent+"市", StringComparison.Ordinal) ? q[(parent.Parent.Length+1)..] :
                q.StartsWith(parent.Parent, StringComparison.Ordinal) ? q[parent.Parent.Length..] :
                q.StartsWith(parent.Pinyin, StringComparison.Ordinal) ? q[parent.Pinyin.Length..] : q;
            foreach (var e in Children(parent.Parent))
            {
                if (exactCity) { hits.Add((4, e.City)); continue; }
                bool Matches(string word) => word == q || word == suffix ||
                    (suffix.Length < q.Length && suffix.StartsWith("shi", StringComparison.Ordinal) && word == suffix[3..]);
                if (e.Terms.Any(Matches) || (suffix.StartsWith(e.District, StringComparison.Ordinal) &&
                    e.Terms.Contains(suffix[e.District.Length..]))) hits.Add((1, e.City));
                else if (suffix.Length > 0 && e.Terms.Any(t =>
                    t.StartsWith(suffix, StringComparison.Ordinal) || t.Contains(q, StringComparison.Ordinal)))
                    hits.Add((3, e.City));
            }
        }
        // An exact district, landmark or alias outranks partial matches. Keep all exact
        // alternatives for ambiguous names (光谷, huangpu), and children of an exact city.
        bool exactPlace = hits.Count != 0 && hits.Min(h => h.Rank) == 1;
        return hits.Where(h => !exactPlace || h.Rank == 1).OrderBy(h => h.Rank)
            .Select(h => h.Place).DistinctBy(c => c.Id).ToArray();
    }

    public static bool NeedsChoice(string query, City[] results)
    {
        if (results.Length < 2 || !results.Any(c => c.DistrictCode != null)) return false;
        string q = LocalQuery(query);
        var first = For(results[0]);
        if (first == null) return false;
        if (first.WholeCity && (q == first.Parent || q == first.Parent+"市" ||
            q == first.Pinyin || q == first.Pinyin + "shi")) return false;
        return true;
    }

    private const int AutomaticLimit = 3_000, DistrictLimit = 25_000, CityLimit = 50_000;
    public static AreaMatch Locate(double latitude, double longitude, double accuracyMeters,
        FixSource source = FixSource.Measured)
    {
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude) || !double.IsFinite(accuracyMeters)
            || Math.Abs(latitude) > 90 || Math.Abs(longitude) > 180 || accuracyMeters <= 0)
            return AreaMatch.Failure(LocationOutcome.Invalid);
        if (source is not (FixSource.Measured or FixSource.Approximate) || accuracyMeters > CityLimit)
            return AreaMatch.Failure(LocationOutcome.UnknownCity);
        if (!Directory.Value.CanLocate) return AreaMatch.Failure(LocationOutcome.IndexUnavailable);

        double radius = accuracyMeters + 80;
        bool coarse = source != FixSource.Measured || accuracyMeters > AutomaticLimit;
        bool insideCoverage = false;
        var possible = new List<PlaceEntry>();
        City? certain = null;
        foreach (var entry in All)
        {
            if (entry.WholeCity || !Boundaries.TryGetValue(entry.Code, out var shape)) continue;
            var (inside, near) = shape.Test(longitude, latitude, radius);
            if (inside)
            {
                insideCoverage = true;
                possible.Insert(0, entry);
                if (!near && !coarse) certain = entry.City;
            }
            else if (near) possible.Add(entry);
        }
        if (certain != null && possible.Count == 1)
            return new(LocationOutcome.District, certain, [certain], [], false);
        if (coarse && !insideCoverage) return AreaMatch.Failure(LocationOutcome.UnknownCity);
        if (possible.Count == 0) return AreaMatch.Failure(LocationOutcome.OutsideCoverage);

        // An intersection alone is not evidence of a city. Never rank a nearby popular
        // city as the current location, or widen district selection beyond its old limit.
        var cities = possible.Select(e => e.Parent).Distinct().Select(name => CityEntry(name)!.City).ToArray();
        City[] districts = accuracyMeters <= DistrictLimit ? possible.Select(e => e.City).ToArray() : [];
        return new(coarse ? LocationOutcome.CityChoices : LocationOutcome.DistrictChoices,
            null, districts, cities, coarse);
    }
}
