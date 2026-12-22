using Oblivious.Core;

// Run from this folder with dotnet run -c Release. No I/O beyond the two bundled
// public tables and stdout. Intentionally independent of the application tests.
var areas = PlaceIndex.All.Where(p => !p.WholeCity).ToArray();
if (areas.Length != 184 || areas.Select(e => e.Parent).Distinct().Count() != 12)
    throw new InvalidDataException("Expected the complete 3.4 directory.");
int rings = 0, vertices = 0, mids = 0, centres = 0, automatic = 0, cross = 0;
int failures = 0;
void Check(bool valid, string code, string issue)
{
    if (!valid && ++failures <= 12) Console.Error.WriteLine($"{code} {issue}");
}
void OnEdge(PlaceEntry owner, double x, double y)
{
    var value = PlaceIndex.Locate(y / 100000, x / 100000, 20, FixSource.Measured);
    Check(value.Outcome == LocationOutcome.DistrictChoices && value.Certain == null &&
        value.Candidates.Any(c => c.DistrictCode == owner.Code) && value.Cities.Any(c => c.Name == owner.Parent),
        owner.Code, "boundary must ask and include the owner");
}
foreach (var area in areas)
{
    var city = area.City;
    // Independent brute-force test with no bounds pruning. Test inside by a ray
    // upwards, compute distance by signed cross product or endpoint distances.
    var distances = areas.Select(other =>
    {
        var (inside, near) = Reference(PlaceIndex.Boundaries[other.Code], city.Latitude, city.Longitude);
        return (other, inside, near);
    }).ToArray();
    Check(distances.Single(a => a.other.Code == area.Code).inside, area.Code, "representative outside");
    foreach (int radius in new[] {20, 3000, 3001, 17000, 25000, 25001, 46000, 50000, 50001})
    {
        var intersecting = distances.Where(a => a.inside || a.near <= radius + 80).ToArray();
        var cities = intersecting.Select(a => a.other.Parent).ToHashSet();
        var districts = intersecting.Select(a => a.other.Code).ToHashSet();
        foreach (var source in new[] {FixSource.Measured, FixSource.Approximate, FixSource.NotCurrent})
        {
            var value = PlaceIndex.Locate(city.Latitude, city.Longitude, radius, source);
            centres++;
            bool excluded = radius > 50000 || source == FixSource.NotCurrent;
            bool coarse = radius > 3000 || source != FixSource.Measured;
            bool precise = !coarse && intersecting is [{inside: true} only] && only.near > radius + 80;
            var outcome = excluded ? LocationOutcome.UnknownCity : coarse ? LocationOutcome.CityChoices :
                precise ? LocationOutcome.District : LocationOutcome.DistrictChoices;
            bool consistent = value.Outcome == outcome && value.Coarse == coarse &&
                (precise ? value.Certain == city : value.Certain == null);
            consistent &= excluded || precise ? value.Cities.Length == 0 :
                value.Cities.Length == cities.Count && cities.SetEquals(value.Cities.Select(c => c.Name));
            consistent &= excluded || radius > 25000 ? value.Candidates.Length == 0 :
                value.Candidates.Length == districts.Count && districts.SetEquals(value.Candidates.Select(c => c.DistrictCode!));
            Check(consistent, area.Code, $"{source} {radius}m got {value.Outcome} expected {outcome}");
            if (value.Certain != null) automatic++;
            if (value.Cities.Length > 1) cross++;
        }
    }
    foreach (var ring in PlaceIndex.Boundaries[area.Code].Rings)
    {
        rings++;
        int last = ring.Length - 2;
        for (int i = 0; i < ring.Length; i += 2)
        {
            OnEdge(area, ring[i], ring[i + 1]); vertices++;
            if (ring[last] != ring[i] || ring[last+1] != ring[i+1])
            {
                OnEdge(area, (ring[last] + ring[i]) * .5, (ring[last+1] + ring[i+1]) * .5);
                mids++;
            }
            last = i;
        }
    }
}
Console.WriteLine($"3.4 public areas={areas.Length} rings={rings} vertices={vertices} nonzero-edge-midpoints={mids}");
Console.WriteLine($"Candidate comparisons={centres} automatic={automatic} multiple-cities={cross}");
Console.WriteLine($"{(failures == 0 ? "PASS" : "FAIL")} {centres+vertices+mids} location queries, {failures} failed assertions");
return failures == 0 ? 0 : 1;

static (bool Inside, double Nearest) Reference(DistrictShape area, double lat, double lon)
{
    double east = 111320 * Math.Cos(lat * Math.PI / 180);
    double min2 = double.PositiveInfinity;
    long hits = 0;
    foreach (var ring in area.Rings)
    {
        double ax = (ring[^2] / 1e5 - lon) * east, ay = (ring[^1] / 1e5 - lat) * 110574;
        for (int i = 0; i < ring.Length; i += 2)
        {
            double bx = (ring[i] / 1e5 - lon) * east, by = (ring[i+1] / 1e5 - lat) * 110574;
            double dx = bx - ax, dy = by - ay;
            if ((ax > 0) != (bx > 0) && ay - ax * dy / dx > 0) hits++;
            double cross = ax * by - ay * bx;
            double r2 = ax * dx + ay * dy >= 0 ? ax * ax + ay * ay :
                bx * dx + by * dy <= 0 ? bx * bx + by * by : cross * cross / (dx * dx + dy * dy);
            min2 = Math.Min(min2, r2);
            ax = bx;
            ay = by;
        }
    }
    return (hits % 2 != 0, Math.Sqrt(min2));
}
