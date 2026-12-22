using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using System.Text.Json;

namespace Oblivious.Core;

internal enum AlertAgency {None,Hko,Nws}
internal sealed record WeatherWarning(string Name,string Agency,long Issued,long? Until,string Area,string Detail);
internal sealed record StormEvent(int Id,int Episode,string Name,double Lon,double Lat,long Begin,long End,long Updated,bool Active);
internal sealed record TrackSegment(double X1,double Y1,double X2,double Y2);
internal sealed record Flash(double Lat,double Lon,long Time,double? Current);
internal sealed record StrikeWindow(long Start,long End,Flash[] Items);
internal static class HazardData
{
    private static string Get(JsonElement e,string key,int limit=220)
    {
        if(!e.TryGetProperty(key,out var field) || field.ValueKind!=JsonValueKind.String)return "";
        var text=(field.GetString()??"").Replace("\r"," ").Replace("\n"," ").Trim();
        return text.Length<=limit?text:text[..limit]+"…";
    }
    private static long Stamp(JsonElement e,string key)
        =>DateTimeOffset.TryParse(Get(e,key),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var when)?when.ToUnixTimeSeconds():0;
    public static AlertAgency Agency(City city,double lat,double lon)
    {
        if(!double.IsFinite(lat)||!double.IsFinite(lon))return AlertAgency.None;
        if((city.Name.Contains("香港") || city.Region.Contains("香港") || city.Country.Contains("香港") ||
            city.Name.Contains("Hong Kong",StringComparison.OrdinalIgnoreCase) || city.Region.Contains("Hong Kong",StringComparison.OrdinalIgnoreCase) ||
            city.DistrictCode?.StartsWith("81",StringComparison.Ordinal)==true) &&
            lat is >=22.12 and <=22.57 && lon is >=113.82 and <=114.48)return AlertAgency.Hko;
        var us=city.Country is "美国" or "美國" or "US" or "USA" or "United States" or "United States of America" or "波多黎各";
        if(us && (lat is >=24 and <=50 && lon is >=-125 and <=-66 ||
            lat is >=51 and <=72 && (lon<=-129 || lon>=172) ||
            lat is >=18 and <=23 && lon is >=-161 and <=-154 ||
            lat is >=17 and <=19 && lon is >=-68 and <=-65))return AlertAgency.Nws;
        return AlertAgency.None;
    }
    public static WeatherWarning[] Warnings(JsonElement root,AlertAgency source,long clock)
    {
        var entries=new List<WeatherWarning>();
        if(source==AlertAgency.Hko){
            foreach(var a in root.EnumerateObject()){
                var p=a.Value;
                var name=Get(p,"name");
                var start=Stamp(p,"issueTime");
                var end=Stamp(p,"expireTime");
                var update=Math.Max(start,Stamp(p,"updateTime"));
                if(string.IsNullOrWhiteSpace(name)||Get(p,"actionCode") is "CANCEL" or "CANCELLED" ||
                    start<=0 || start>clock+120 || update>clock+120 || end>0 && end<=clock)continue;
                entries.Add(new(name,"香港天文台",update,end>0?end:null,"香港",Get(p,"code")));
            }
        }else if(source==AlertAgency.Nws){
            foreach(var item in root.GetProperty("features").EnumerateArray()){
                var p=item.GetProperty("properties");
                var start=Stamp(p,"effective");
                var end=Stamp(p,"expires");
                var finish=Stamp(p,"ends");
                if(finish>0)end=Math.Min(end,finish);
                var name=Get(p,"event");
                if(name.Length==0 || Get(p,"status")!="Actual" || Get(p,"messageType") is not ("Alert" or "Update") ||
                    start<=0 || start>clock || end<=clock)continue;
                entries.Add(new(name,Get(p,"senderName"),start,end,Get(p,"areaDesc"),Get(p,"headline",440)));
            }
        }
        return entries.Distinct().OrderByDescending(n=>n.Issued).Take(64).ToArray();
    }
    private static (double x,double y)? Coord(JsonElement pair){
        if(pair.ValueKind!=JsonValueKind.Array || pair.GetArrayLength()<2 ||
           Feeds.Number(pair[0]) is not {} x || Feeds.Number(pair[1]) is not {} y || Math.Abs(x)>180||Math.Abs(y)>90)return null;
        return (x,y);
    }
    public static StormEvent[] Storms(JsonElement root,long clock)
    {
        List<StormEvent> result=[];
        foreach(var f in root.GetProperty("features").EnumerateArray()){
            if(!f.TryGetProperty("geometry",out var g) || g.ValueKind!=JsonValueKind.Object || Get(g,"type")!="Point" ||
                Coord(g.GetProperty("coordinates")) is not {} point)continue;
            var p=f.GetProperty("properties");
            if(Get(p,"eventtype")!="TC" || !p.GetProperty("eventid").TryGetInt32(out int id)||id<=0 ||
               !p.GetProperty("episodeid").TryGetInt32(out int episode)||episode<=0)continue;
            var begin=Stamp(p,"fromdate");var end=Stamp(p,"todate");var update=Stamp(p,"datemodified");
            if(begin<=0 || begin>clock+3600 || end<begin || update<=0)continue;
            bool active=(Get(p,"iscurrent").Equals("true",StringComparison.OrdinalIgnoreCase) ||
                    p.TryGetProperty("iscurrent",out var b)&&b.ValueKind==JsonValueKind.True) &&
                    update>=clock-86400 && update<=clock+600 && end>=clock-43200;
            result.Add(new(id,episode,Get(p,"eventname",50),point.x,point.y,begin,end,update,active));
        }
        return result.OrderByDescending(p=>p.Active).ThenByDescending(p=>p.End).DistinctBy(p=>p.Id).Take(120).ToArray();
    }
    private static readonly Lazy<Dictionary<int,(StormEvent Record,TrackSegment[] Segments)>> ClosedEvents=new(()=>{
        string file=Path.Combine(AppContext.BaseDirectory,"Assets","Atlas","storm-history.json");
        using var doc=JsonDocument.Parse(File.ReadAllBytes(file));
        var closed=new Dictionary<int,(StormEvent,TrackSegment[])>();
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        foreach(var group in doc.RootElement.EnumerateArray()){
            var storm=Storms(group,now).FirstOrDefault();
            if(storm==null||storm.Active || storm.End>=now)continue;
            var track=Track(group,storm);
            if(track.Length>0)closed[storm.Id]=(storm,track);
        }
        return closed;
    });
    internal static StormEvent[] History()=>ClosedEvents.Value.Values.Select(p=>p.Record).OrderByDescending(p=>p.End).ToArray();
    internal static TrackSegment[]? SavedTrack(StormEvent storm)=>
        !storm.Active && ClosedEvents.Value.TryGetValue(storm.Id,out var row) &&
        row.Record.Name==storm.Name && row.Record.Episode==storm.Episode && row.Record.Updated==storm.Updated ?row.Segments:null;
    public static TrackSegment[] Track(JsonElement root,StormEvent storm)
    {
        var result=new List<TrackSegment>();
        foreach(var f in root.GetProperty("features").EnumerateArray()){
            var p=f.GetProperty("properties");var g=f.GetProperty("geometry");
            if(Get(p,"eventtype")!="TC" || Get(g,"type")!="LineString" ||
                p.GetProperty("eventid").GetInt32()!=storm.Id || p.GetProperty("episodeid").GetInt32()!=storm.Episode)continue;
            (double x,double y)? last=null;
            foreach(var c in g.GetProperty("coordinates").EnumerateArray()){
                var next=Coord(c);
                if(last is {} a && next is {} b && Math.Abs(MapRegion.Wrap(a.x-b.x))<30 && Math.Abs(a.y-b.y)<30)
                    result.Add(new(a.x,a.y,b.x,b.y));
                last=next;
                if(result.Count>=4096)return result.ToArray();
            }
        }
        return result.ToArray();
    }
    // Service query envelope. Absence of a returned detection is not proof of network coverage.
    public static bool LightningArea(double lat,double lon)=>lat is >=54 and <=71.5 && lon is >=7 and <=32;
    public static StrikeWindow Strikes(byte[] payload,MapRegion region,long begin,long end)
    {
        using var input=new MemoryStream(payload);
        using var reader=XmlReader.Create(input,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=12582912});
        var root=XDocument.Load(reader).Root??throw new InvalidDataException();
        XNamespace wfs="http://www.opengis.net/wfs/2.0", met="http://xml.fmi.fi/schema/wfs/2.0", gml="http://www.opengis.net/gml/3.2";
        if(root.Name!=wfs+"FeatureCollection" || !int.TryParse(root.Attribute("numberReturned")?.Value,out var count) ||
            count<0 || count>40000 || root.Elements(wfs+"member").Count()!=count)throw new InvalidDataException("闪电资料不完整");
        var values=new Dictionary<(double lat,double lon,long stamp),Flash>();
        foreach(var p in root.Descendants(met+"BsWfsElement")){
            if(p.Element(met+"ParameterName")?.Value is not ("multiplicity" or "peak_current"))continue;
            var position=p.Descendants(gml+"pos").FirstOrDefault()?.Value.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if(position?.Length!=2||!double.TryParse(position[0],NumberStyles.Float,CultureInfo.InvariantCulture,out double lat)||
               !double.TryParse(position[1],NumberStyles.Float,CultureInfo.InvariantCulture,out double lon)|| Math.Abs(lat)>90||Math.Abs(lon)>180||
               !region.Contains(lon,lat)||!DateTimeOffset.TryParse(p.Element(met+"Time")?.Value,CultureInfo.InvariantCulture,
               DateTimeStyles.AssumeUniversal,out var time))continue;
            long stamp=time.ToUnixTimeSeconds();
            if(stamp<begin||stamp>end)continue;
            var key=(lat,lon,stamp);
            values.TryAdd(key,new(lat,lon,stamp,null));
            if(p.Element(met+"ParameterName")?.Value=="peak_current" &&
                double.TryParse(p.Element(met+"ParameterValue")?.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out var current) &&
                double.IsFinite(current))values[key]=new(lat,lon,stamp,current);
        }
        return new(begin,end,values.Values.OrderBy(f=>f.Time).ToArray());
    }
}
internal sealed partial class Feeds
{
    public Task<FeedResult<WeatherWarning[]>> WarningsAsync(AlertAgency agency,double lat,double lon,CancellationToken token){
        var url=agency switch{
            AlertAgency.Hko=>"https://data.weather.gov.hk/weatherAPI/opendata/weather.php?dataType=warnsum&lang=sc",
            AlertAgency.Nws=>FormattableString.Invariant($"https://api.weather.gov/alerts/active?point={lat:F4},{lon:F4}"),
            _=>throw new ArgumentOutOfRangeException(nameof(agency))
        };
        return JsonAsync(url,TimeSpan.FromMinutes(2),TimeSpan.FromMinutes(2),
            root=>HazardData.Warnings(root,agency,DateTimeOffset.UtcNow.ToUnixTimeSeconds()),token,14);
    }
    public Task<FeedResult<StormEvent[]>> StormsAsync(CancellationToken token){
        var now=DateTimeOffset.UtcNow;
        var url="https://www.gdacs.org/gdacsapi/api/events/geteventlist/SEARCH?eventlist=TC"+
            FormattableString.Invariant($"&fromDate={now.AddDays(-180):yyyy-MM-dd}&toDate={now.AddDays(1):yyyy-MM-dd}");
        return ReadAsync(url,TimeSpan.FromMinutes(20),TimeSpan.FromMinutes(20),bytes=>{
            using var doc=JsonDocument.Parse(bytes);
            return HazardData.Storms(doc.RootElement,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        },token,11,true);
    }
    public Task<FeedResult<TrackSegment[]>> TrackAsync(StormEvent storm,CancellationToken token){
        var url="https://www.gdacs.org/gdacsapi/api/polygons/getgeometry?eventtype=TC"+
            FormattableString.Invariant($"&eventid={storm.Id}&episodeid={storm.Episode}");
        var age=storm.Active?TimeSpan.FromMinutes(20):TimeSpan.FromDays(5);
        return JsonAsync(url,age,age,root=>HazardData.Track(root,storm),token,18);
    }
    public Task<FeedResult<StrikeWindow>> LightningAsync(MapRegion region,CancellationToken token){
        if(!HazardData.LightningArea(region.City.Latitude,region.X))throw new ArgumentOutOfRangeException();
        long end=DateTimeOffset.UtcNow.ToUnixTimeSeconds()/120*120-60;
        long begin=end-1800;
        static string Stamp(long t)=>DateTimeOffset.FromUnixTimeSeconds(t).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture);
        var bounds=FormattableString.Invariant($"{region.West:F5},{MapRegion.Latitude(region.South):F5},{region.East:F5},{MapRegion.Latitude(region.North):F5}");
        var url="https://opendata.fmi.fi/wfs?service=WFS&version=2.0.0&request=GetFeature&storedquery_id=fmi::observations::lightning::simple"+
            $"&starttime={Stamp(begin)}&endtime={Stamp(end)}&bbox={bounds},EPSG:4326";
        return ReadAsync(url,TimeSpan.FromMinutes(2),TimeSpan.FromMinutes(2),bytes=>HazardData.Strikes(bytes,region,begin,end),token,18);
    }
}
