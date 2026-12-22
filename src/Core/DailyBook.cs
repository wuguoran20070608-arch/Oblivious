using System.IO.Compression;
using System.Text.Json;
using System.Globalization;

namespace Oblivious.Core;

internal enum Basis { History, Archive, Forecast, Climate, Missing }
internal sealed record Daily(DateOnly date,double hi,double lo,double? mm,double? rh,double? wind,double? mean,
    int? code=null,double? rain=null,double? snow=null,double? dir=null,Basis source=Basis.History);
internal sealed record Extra(DateOnly date,double? rain,double? snow,double? dir);
internal sealed record SymbolStat(string md,int[] modes,int count);
internal sealed record ClimateDay(double hi,double lo,double? wet,int n,SymbolStat Symbols);

internal sealed class DailyBook
{
    public DateOnly Today {get;}
    public DateOnly Start=>new(Today.Year,Today.Month,1);
    public DateOnly Last {get;}
    internal Dictionary<DateOnly,Daily> Rows {get;}=[];
    internal Dictionary<int,ClimateDay> Normals {get;}=[];
    internal bool Stale {get;set;}
    internal bool HasClimate=>Normals.Count==366;
    internal static int Key(DateOnly d)=>d.Month*100+d.Day;
    internal DailyBook(DateOnly today,DateOnly last){Today=today;Last=last;}
    internal DailyBook(Weather w)
    {
        Today=DateOnly.FromDateTime(w.Time);
        var line=ForecastTimeline.From(w);
        Last=DateOnly.FromDateTime(line.Dates[^1].Date);
        foreach(var day in line.Dates){
            var d=DateOnly.FromDateTime(day.Date);
            var h=line.Samples[day.Range.First..day.Range.Limit];
            if(!double.IsFinite(day.Daily.High) || !double.IsFinite(day.Daily.Low))continue;
            double? Value(Func<Hour,double> f,bool sum=false){
                var series=h.Select(f).ToArray();
                if(!day.Complete || !series.All(double.IsFinite))return null;
                return sum?series.Sum():series.Average();
            }
            double? direction=null;
            if(day.Complete && h.All(x=>double.IsFinite(x.WindFrom) && double.IsFinite(x.WindSpeed))){
                var x=h.Sum(v=>Math.Sin(v.WindFrom*Math.PI/180)*v.WindSpeed);
                var y=h.Sum(v=>Math.Cos(v.WindFrom*Math.PI/180)*v.WindSpeed);
                if(Math.Abs(x)+Math.Abs(y)>1e-7)direction=(Math.Atan2(x,y)*180/Math.PI+360)%360;
            }
            var mm=day.Daily.TotalMm;
            Rows[d]=new(d,day.Daily.High,day.Daily.Low,double.IsFinite(mm)?mm:Value(a=>a.Precipitation,true),
                Value(a=>a.Humidity),Value(a=>a.WindSpeed),Value(a=>a.Temperature),
                day.Daily.Code,Value(a=>a.Rain,true),Value(a=>a.Snowfall,true),direction,
                d<Today?Basis.Archive:Basis.Forecast);
        }
    }
    internal bool Covers(DateOnly from, DateOnly through)
    {
        for (int day = from.DayNumber; day <= through.DayNumber; day++)
            if (!Rows.ContainsKey(DateOnly.FromDayNumber(day))) return false;
        return true;
    }
    internal DailyBook Copy()
    {
        var target=new DailyBook(Today,Last){Stale=Stale};
        foreach(var p in Rows)target.Rows[p.Key]=p.Value;
        foreach(var p in Normals)target.Normals[p.Key]=p.Value;
        return target;
    }
    internal void Merge(IEnumerable<Daily> rows)
    {
        foreach(var row in rows){
            if(row.date>=Today || row.hi<row.lo || !double.IsFinite(row.hi) || !double.IsFinite(row.lo))continue;
            if(Rows.TryGetValue(row.date,out var old) && old.source<=row.source){
                // Higher priority records are never replaced by a different provider's fallback.
                if(old.source==row.source && old.code==null && row.code.HasValue)
                    Rows[row.date]=old with {code=row.code};
                continue;
            }
            Rows[row.date]=row;
        }
    }
    internal void Climate(SymbolStat[]? packed=null)
    {
        var stats=packed?.ToDictionary(x=>x.md);
        foreach(var group in Rows.Values.Where(r=>r.source==Basis.History && r.date.Year is >=1991 and <=2020)
            .GroupBy(x=>Key(x.date))){
            var first=group.First().date;
            var md=first.ToString("MM-dd",CultureInfo.InvariantCulture);
            if(group.Count()!=(group.Key==229?8:30))continue;
            var wet=group.Select(x=>x.mm).OfType<double>().ToArray();
            var counts=group.Select(r=>r.code).OfType<int>().GroupBy(x=>x).OrderByDescending(a=>a.Count()).ThenBy(a=>a.Key).ToArray();
            int top=counts.FirstOrDefault()?.Count()??0;
            var symbols=stats?.GetValueOrDefault(md)??new SymbolStat(md,counts.Where(a=>a.Count()==top).Select(a=>a.Key).ToArray(),top);
            Normals[group.Key]=new(group.Average(x=>x.hi),group.Average(x=>x.lo),
                wet.Length==group.Count()?wet.Count(mm=>mm>=.1)/(double)wet.Length:null,group.Count(),symbols);
        }
    }

    internal static string Grid(City city) => FormattableString.Invariant(
        $"{Math.Round(city.Latitude*4)/4:F2}-{Math.Round(city.Longitude*4)/4:F2}");
    internal bool AddPack(City city,string zone)
    {
        if(zone!="Asia/Shanghai")return false;
        string grid=Grid(city);
        string dir=Path.Combine(AppContext.BaseDirectory,"Assets","History");
        string FileName(string suffix)=>Path.Combine(dir,$"ERA5-{grid}-{suffix}.json.gz");
        byte[] Unpack(string suffix){
            using var stream=new GZipStream(File.OpenRead(FileName(suffix)),CompressionMode.Decompress);
            using var decoded=new MemoryStream();
            stream.CopyTo(decoded);
            return decoded.ToArray();
        }
        if(File.Exists(FileName("archive"))){
            var history=JsonSerializer.Deserialize<Daily[]>(Unpack("archive"));
            var details=JsonSerializer.Deserialize<Extra[]>(Unpack("extras"));
            var modes=JsonSerializer.Deserialize<SymbolStat[]>(Unpack("modes"));
            if(history==null || details==null || modes==null || history.Any(d=>d==null) ||
                details.Any(d=>d==null) || modes.Any(m=>m?.md==null || m.modes==null))
                throw new InvalidDataException("本地气候资料不完整。");
            var extra=details.ToDictionary(x=>x.date);
            Merge(history.Select(d=>extra.TryGetValue(d.date,out var e)?d with {rain=e.rain,snow=e.snow,dir=e.dir}:d));
            Climate(modes);
        }else if(File.Exists(FileName("1991")) && File.Exists(FileName("2006"))){
            foreach(int year in new[]{1991,2006}){
                using var data=JsonDocument.Parse(Unpack(year.ToString(CultureInfo.InvariantCulture)));
                Merge(Feeds.ParseDaily(data.RootElement,Basis.History));
            }
            Climate();
        }
        return HasClimate;
    }
}

internal sealed partial class Feeds
{
    private const string HistoryFields="temperature_2m_max,temperature_2m_min,temperature_2m_mean,precipitation_sum,rain_sum,snowfall_sum,wind_speed_10m_mean,relative_humidity_2m_mean,wind_direction_10m_dominant,weather_code";
    internal static Daily[] ParseDaily(JsonElement root,Basis origin)
    {
        var day=root.GetProperty("daily");
        var result=new List<Daily>();
        // Enumerate columns once. Avoid repeated indexing into long JSON arrays.
        var columns=day.EnumerateObject().Where(x=>x.Value.ValueKind==JsonValueKind.Array)
            .ToDictionary(x=>x.Name,x=>x.Value.EnumerateArray().ToArray());
        var keys=columns["time"];
        if(keys.Length>16000)throw new InvalidDataException();
        for(int i=0;i<keys.Length;i++){
            double? N(string k)=>columns.TryGetValue(k,out var a) && i<a.Length?Number(a[i]):null;
            double? B(string k,double top)=>N(k) is {} v && v>=0 && v<=top?v:null;
            var d=DateOnly.ParseExact(keys[i].GetString()!,"yyyy-MM-dd",CultureInfo.InvariantCulture);
            if (N("temperature_2m_max") is not {} high || N("temperature_2m_min") is not {} low ||
                high<low || high>80 || low< -120)continue;
            var rain=B("rain_sum",5000);
            if(origin==Basis.Archive && columns.ContainsKey("showers_sum"))rain+=B("showers_sum",5000);
            result.Add(new(d,high,low,B("precipitation_sum",5000),B("relative_humidity_2m_mean",100),
                B("wind_speed_10m_mean",600),N("temperature_2m_mean"),(int?)B("weather_code",99),rain,B("snowfall_sum",3000),
                B("wind_direction_10m_dominant",360),origin));
        }
        if(result.Count==0)throw new InvalidDataException("该时段暂无历史数据");
        return result.ToArray();
    }
    internal Task<FeedResult<Daily[]>> PastAsync(City city,string zone,DateOnly start,DateOnly end,bool archive,CancellationToken token,bool revalidate=false)
    {
        var api=archive?"https://api.open-meteo.com/v1/forecast?":"https://archive-api.open-meteo.com/v1/archive?";
        var url=api+Coords(city)+"&timezone="+Uri.EscapeDataString(zone)+
            FormattableString.Invariant($"&start_date={start:yyyy-MM-dd}&end_date={end:yyyy-MM-dd}")+
            (archive?"":"&models=era5")+"&daily="+HistoryFields+(archive?",showers_sum":"");
        bool fixedRange=end.Year<=DateTime.UtcNow.Year-2;
        // Explicit retries must reach the provider even when an incomplete response is still fresh.
        var age=revalidate?TimeSpan.Zero:fixedRange?TimeSpan.FromDays(365):TimeSpan.FromHours(12);
        return JsonAsync(url,age,TimeSpan.FromDays(730),
            root=>ParseDaily(root,archive?Basis.Archive:Basis.History),token,34);
    }
}
