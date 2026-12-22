using System.Text.Json;
using System.Text.Json.Nodes;
using Oblivious.Core;
using Metric = Oblivious.Core.ForecastMetric;

/// <summary>Local fixtures. No network, computer time zone, saved settings or weather cache required.</summary>
internal static class ForecastChecks
{
    private static readonly City City = WeatherService.Wuhan;
    private static Weather Parse(JsonNode body,bool cached=false) =>
        WeatherService.Parse(JsonSerializer.SerializeToUtf8Bytes(body),City,DateTimeOffset.UnixEpoch,cached);

    private static JsonObject Fixture(DateTime date,string zone,int hour=10)
    {
        var tz=TimeZoneInfo.FindSystemTimeZoneById(zone);
        long Epoch(DateTime t) => new DateTimeOffset(t,tz.GetUtcOffset(t)).ToUnixTimeSeconds();
        var start = date.AddDays(-1);
        var now = date.AddHours(hour).AddMinutes(15);
        long first=Epoch(start),current=Epoch(now);
        int length=checked((int)((Epoch(start.AddDays(11))-first)/3600));
        var days=Enumerable.Range(0,11).Select(d=>start.AddDays(d)).ToArray();
        var times=Enumerable.Range(0,length).Select(h=>first+h*3600).ToArray();
        var local=times.Select(t=>TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(t),tz).DateTime).ToArray();
        T[] Repeat<T>(T item,int? n=null) => Enumerable.Repeat(item,n??length).ToArray();
        return JsonSerializer.SerializeToNode(new {
            timezone=zone,utc_offset_seconds=(int)tz.GetUtcOffset(now).TotalSeconds,
            current=new {time=current,temperature_2m=2.8,apparent_temperature=-1.1,weather_code=0,is_day=1,wind_speed_10m=28.5,
                wind_direction_10m=315,relative_humidity_2m=72,pressure_msl=1015.5,visibility=12500,uv_index=2.5,precipitation=4.8},
            hourly=new { time=times,temperature_2m=local.Select(t=>t.Hour-7),weather_code=Repeat(2),
                is_day=local.Select(t=>t.Hour is >=7 and <18?1:0),wind_speed_10m=Repeat(12),wind_direction_10m=Repeat(180),
                precipitation_probability=Repeat(42), precipitation=Repeat(2.4),rain=Repeat(.6),showers=Repeat(.2),snowfall=Repeat(1.1),
                wind_gusts_10m=Repeat(34),apparent_temperature=Repeat(1.5),relative_humidity_2m=Repeat(58),dew_point_2m=Repeat(-2.7),
                cloud_cover=local.Select(t=>t.Hour is >=7 and <18?60:10),pressure_msl=Repeat(1018),uv_index=Repeat(3.8),visibility=Repeat(8100) },
            daily=new { time=days.Select(Epoch),temperature_2m_max=Repeat(16,11),temperature_2m_min=Repeat(-7,11),
                weather_code=Repeat(2,11),precipitation_probability_max=Repeat(52,11),precipitation_sum=Repeat(24.5,11),
                sunrise=days.Select(d=>Epoch(d.AddHours(7).AddMinutes(12))),sunset=days.Select(d=>Epoch(d.AddHours(17).AddMinutes(25))) },
            minutely_15=new { time=Enumerable.Range(0,20).Select(i=>current+900*i),precipitation=Repeat(.25,20),
                rain=Repeat(.25,20),showers=Repeat(0,20),snowfall=Repeat(0,20) }
        })!.AsObject();
    }

    public static async Task Run(Action<bool,string> check)
    {
        DateTime date=new(2026,12,31);
        JsonObject Original() => Fixture(date,"Asia/Shanghai");
        var raw=Original();
        var weather=Parse(raw);
        var f=weather.Timeline!;
        var h=f.Samples[f.Current];
        check(f.Today==1 && f.Current==34 && f.Dates.Length==11 && f.Samples.Length==264,"past plus ten local dates");
        check(weather.Hours[0]==h && f.Samples[0].Time==date.AddDays(-1) && weather.Days[0].Date==date,"unchanged live projections");
        check(f.Rolling is {First:32,Count:24} && f.DateOf(48)==2 && f.SameHourOn(34,2)==58,"rolling window and day indexing");
        check(f.TomorrowMorning==56 && f.Samples[56].Time==new DateTime(2027,1,1,8,0,0),"new year morning");
        check(f.Dates[1] is {DayCloud:60,NightCloud:10,DayCode:2,NightCode:2,Complete:true},"day/night aggregate");
        check(f.Dates[1].Daily.TotalMm==24.5 && f.Dates[1].Daily.RainChance==52,"daily water, not sum of rounded amounts");
        check(f.Dates[1].Daily.Sunset==date.AddHours(17).AddMinutes(25) && f.Dates[1].Daily.SunsetInstant-h.Instant==26700,"minute-accurate sunset");
        check(h.Temperature==2.8 && h.Apparent==-1.1 && h.WindSpeed==28.5 && h.VisibilityKm==12.5,"current instant projection");
        check(h.Precipitation==2.4 && Math.Abs(h.Rain-.8)<.0001 && h.Snowfall==1.1 && h.RainChance==42,"hour keeps its own water and snow units");
        check(h is {Pressure:1015.5,WindFrom:315,Humidity:72,Uv:2.5,DewPoint:-2.7,Gust:34} && f.Samples[36].VisibilityKm==8.1,"secondary fields and metres to kilometres");
        check(f.Bounds(f.Dates[1],Metric.Wind)==(12,28.5) && f.Bounds(f.Dates[1],Metric.Overview)==(-7,16),"metric range and official daily range");
        check(Enum.GetValues<Metric>().All(m=>double.IsFinite(ForecastTimeline.Value(h,m))),"all nine metrics");
        check(f.ShortRain is {Length:16} && f.ShortRain[0].Time==weather.Time.AddMinutes(15) && f.ShortRain[^1].Time==weather.Time.AddHours(4),"16 future quarters");
        check(f.ShortRain[0] is {Rate:1,Amount:.25,Kind:PrecipitationKind.Rain} && f.ShortRain.Sum(s=>s.Amount)==4,"rate versus accumulation");
        check(ForecastTimeline.Kind(0,.4)==PrecipitationKind.Snow && ForecastTimeline.Kind(.2,.4)==PrecipitationKind.Mixed &&
            ForecastTimeline.Kind(double.NaN,double.NaN)==PrecipitationKind.Unspecified,"rain phase");
        var accumulated=ForecastTimeline.Cumulative([.1,.2,double.NaN,2.3,0]);
        check(Math.Abs(accumulated[1]-.3)<.0001 && accumulated.Skip(2).All(double.IsNaN),"cumulative water stops at missing interval");
        check(new[]{0d,2.99,3,5.9,6,7.9,8,10.9,11,double.NaN}.Select(ForecastTimeline.UvGrade)
            .SequenceEqual(["低","低","中等","中等","高","高","很高","很高","极高","—"]),"UV thresholds");

        foreach(var (dateOfChange,length) in new[]{(new DateTime(2026,3,8),23),(new DateTime(2026,11,1),25)})
        {
            var r=Parse(Fixture(dateOfChange,"America/New_York"));
            var t=r.Timeline!;
            var range=t.Dates[t.Today].Range;
            var day=t.Samples[range.First..range.Limit];
            check(range.Count==length && t.Dates[t.Today].Complete,"23/25 hours are complete civil days");
            check(t.Dates.Length==11 && t.Dates.All(d=>d.Daily.Sunrise?.Hour==7 && d.Daily.Sunset?.Hour==17),"daily DST calendar and sun events");
            check(t.Samples[t.TomorrowMorning].Time==dateOfChange.AddDays(1).AddHours(8),"DST next morning");
            check(day.Zip(day.Skip(1)).All(p=>p.Second.Instant-p.First.Instant==3600),"elapsed time through offset change");
            if(length==23)
                check(!day.Any(x=>x.Time.Hour==2) && t.Samples[t.SameHourOn(2,t.Today)].Time.Hour==3,"spring gap chooses next valid hour");
            else check(day[1].Time==day[2].Time && t.Find(day[1].Instant)!=t.Find(day[2].Instant),"both autumn 01:00 readings reachable");
        }
        var kathmandu=Parse(Fixture(date,"Asia/Kathmandu",23)).Timeline!;
        check(kathmandu.Current==47 && kathmandu.Samples[kathmandu.Current].Time.Minute==0 && kathmandu.Rolling.Count==24,"45 minute time zone and late day");
        var utc=Parse(Fixture(date,"Etc/UTC",0)).Timeline!;
        check(utc.Rolling.First==22 && utc.Samples[utc.Rolling.First].Time.Day==30,"midnight context from past day");
        var missing=Original();missing["hourly"]!["precipitation_probability"]![35]=null;
        foreach(string key in new[]{"wind_speed_10m","cloud_cover","relative_humidity_2m","apparent_temperature","visibility","precipitation","uv_index"})
            missing["hourly"]![key]![35]=null;
        var gap=Parse(missing).Timeline!.Samples[35];
        check(gap.RainChance==-1 && new[]{gap.Apparent,gap.WindSpeed,gap.Cloud,gap.Humidity,gap.VisibilityKm,gap.Precipitation,gap.Uv}.All(double.IsNaN),
            "missing values stay unknown");
        var fine=Original();fine["minutely_15"]!["time"]![4]=0;
        check(Parse(fine).Timeline!.ShortRain.Length==0,"broken short series unavailable");
        fine=Original();fine["minutely_15"]!.AsObject().Remove("precipitation");
        check(Parse(fine).Timeline!.ShortRain.Length==0,"no hidden zeroes in short forecast");
        var broken=Original();broken["hourly"]!["time"]![42]=0;
        try { Parse(broken);check(false,"broken hourly stamp accepted"); } catch(JsonException) { check(true,"nonmonotone series refused"); }

        // Actual v1-shaped cache with only 24 hours and a subset of today's fields.
        var old=Original();old.Remove("minutely_15");
        var oldGroup=old["hourly"]!.AsObject();
        foreach(string key in oldGroup.Select(kv=>kv.Key).ToArray())
            if (key is "time" or "temperature_2m" or "weather_code" or "is_day" or "wind_speed_10m" or "precipitation_probability")
                oldGroup[key]=new JsonArray(oldGroup[key]!.AsArray().Skip(34).Take(24).Select(v=>v!.DeepClone()).ToArray());
            else oldGroup.Remove(key);
        var dir=Path.Combine(AppContext.BaseDirectory,"checks",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir,"forecast-v1-"+City.Key+".json"),old.ToJsonString());
        var service=new WeatherService(dir);
        var cached=await service.ReadCacheAsync(City);
        check(cached is {IsCached:true,Hours.Length:24,Timeline.Samples.Length:24,Timeline.ShortRain.Length:0},"v1 24 hour offline cache");
        var tc=cached!.Timeline!;
        check(tc.Dates.Length==2 && !tc.Dates[0].Complete && tc.Rolling==new ForecastRange(0,24) &&
            double.IsNaN(tc.Bounds(tc.Dates[0],Metric.Wind).Low),"partial calendar days");
        check(double.IsNaN(tc.Samples[2].Precipitation) && double.IsNaN(tc.Samples[2].DewPoint),"optional fields absent in v1");
        var upgraded=Path.Combine(dir,"forecast-v2-"+City.Key+".json");
        await File.WriteAllTextAsync(upgraded,"{");
        check((await service.ReadCacheAsync(City))?.Timeline?.Samples.Length==24,"invalid v2 falls back to valid v1");
        var offset=Original();
        offset["timezone"]="Unknown/Offline";
        offset["utc_offset_seconds"]=1;
        await File.WriteAllTextAsync(upgraded,offset.ToJsonString());
        check((await service.ReadCacheAsync(City))?.Timeline?.Samples.Length==24,"malformed offset falls back to v1");
        offset["utc_offset_seconds"]=8*3600;
        offset["timezone"]="";
        await File.WriteAllTextAsync(upgraded,offset.ToJsonString());
        check((await service.ReadCacheAsync(City))?.Timeline?.Samples.Length==24,"empty zone falls back to v1");
        using var http=new HttpClient(new Offline());
        var offlineService=new WeatherService(dir,http);
        check(ReferenceEquals(cached,await offlineService.GetAsync(City,default,cached)),"failure reuses already parsed cached response");
        try{await offlineService.GetAsync(WeatherService.Popular[2],default,cached);check(false,"mixed cities");}
        catch(HttpRequestException){check(true,"fallback never crosses cities");}
        try{await offlineService.GetAsync(City,new CancellationToken(true),cached);check(false,"cancel ignored");}
        catch(OperationCanceledException){check(true,"canceled request ignores cached snapshot");}
        await File.WriteAllTextAsync(upgraded,raw.ToJsonString());
        check((await service.ReadCacheAsync(City))?.Timeline?.Samples.Length==264,"v2 preferred when valid");

        // US Naval Observatory UTC phase timings. A low order lunar model should be within one per cent of a lunation.
        foreach(var (utcDate,fraction,name) in new (DateTimeOffset,double,string)[]{
            (new(2026,11,9,7,2,0,TimeSpan.Zero),0,"新月"),(new(2026,12,17,5,42,0,TimeSpan.Zero),.25,"上弦月"),
            (new(2026,12,24,1,28,0,TimeSpan.Zero),.5,"满月"),(new(2026,12,1,6,8,0,TimeSpan.Zero),.75,"下弦月")})
        {
            var phase=MoonPhase.At(utcDate.ToUnixTimeSeconds());
            double error=Math.Abs(phase.Fraction-fraction);
            check(Math.Min(error,1-error)<.01 && phase.Name==name && phase.Lit is >=0 and <=1,"USNO "+name);
        }
        check(MoonPhase.At(new DateTimeOffset(2026,12,21,10,0,0,TimeSpan.Zero).ToUnixTimeSeconds()).Name=="盈凸月","reference phase");
        foreach (int n in new[]{1,2,7,16,23,24,25})
        foreach(double width in new double[]{228,385,553,860,1210})
        foreach(double s in new[]{1,1.5,2,2.25})
        {
            var axis=ForecastAxis.Create(45,width,n,s,n==16);
            check(Enumerable.Range(0,n).All(i=>axis.Nearest(axis.Center(i))==i && axis.Edge(i)<=axis.Center(i) && axis.Edge(i+1)>axis.Center(i)),
                "layout hit coverage");
            check(axis.Labels().All(i=>i<n) && axis.Labels().Any() && Math.Abs(axis.Edge(n)-45-width)<1e-5,"ticks inside plot");
        }
        var reference=ForecastAxis.Create(45,860,24,1,false);
        check(reference.Labels().Count()==12 && ForecastAxis.Create(38,552,24,1,false).Labels().Count()==6,"940 / 620 label density");
        check(Math.Abs(reference.Center(9+25/60d)-reference.Center(9)-reference.Step*25/60)<.0001,"17:25 subhour placement");
        foreach (var metric in Enum.GetValues<Metric>())
        {
            var scale=ForecastScale.For(metric,[]);
            check(scale.Step>0 && double.IsFinite(scale.Max) && double.IsNaN(scale.Project(double.NaN,0,100)),"empty scale "+metric);
        }
        var storm=ForecastScale.For(Metric.Precipitation,[0,86.7,18,121]);
        check(storm.Min==0 && storm.Max>=121 && storm.Project(121,35,350)>35,"intense rain stays in range");
        var sunny=ForecastScale.For(Metric.Overview,[-2,0,6]);
        check(sunny.Min==-15 && sunny.Max==25 && sunny.Project(6,95,308)>95,"reference temperature axis");
        check(ForecastScale.For(Metric.Overview,[-32,45]).Max>=45 && ForecastScale.For(Metric.Overview,[-32,45]).Min<=-32,"temperature extremes");
    }
}
