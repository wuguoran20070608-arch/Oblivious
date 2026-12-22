using System.Globalization;
using Oblivious.Core;
using System.Net;
using System.Text.Json.Nodes;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
var cache = Path.Combine(AppContext.BaseDirectory, "checks", Guid.NewGuid().ToString("N"));
var city = WeatherService.Wuhan;
var checks = 0;
void Check(bool condition, string test)
{
    if (!condition) throw new InvalidOperationException(test);
    checks++;
}
if(args.Contains("--location-timing"))
{
    var timer=System.Diagnostics.Stopwatch.StartNew();
    var loaded=PlaceIndex.All.Count;
    timer.Stop();
    Check(loaded==196, "complete directory for benchmark");
    Console.WriteLine(FormattableString.Invariant($"load,0,{timer.Elapsed.TotalMilliseconds:F4}"));
    foreach (var radius in new[] {50,17000,46000,50001})
        for (int i=0;i<=30;i++)
        {
            timer.Restart();
            var result=PlaceIndex.Locate(30.514,114.414,radius);
            timer.Stop();
            Check(radius switch {50 => result.Certain != null, 50001 => result.Cities.Length==0,
                _ => result.Cities.Length==1}, "stable repeated matches");
            Console.WriteLine(FormattableString.Invariant($"{radius},{i},{timer.Elapsed.TotalMilliseconds:F4}"));
        }
    return;
}
if(args.Contains("--index-unavailable"))
{
    Check(PlaceIndex.Locate(30.514,114.414,50) is {Outcome:LocationOutcome.IndexUnavailable, Certain:null},
        "broken index never switches city");
    Check(WeatherService.Popular.Count==12, "manual city choices survive missing index");
    Console.WriteLine($"PASS {checks} unavailable index assertions");
    return;
}
if(args.Contains("--reverse-simulation"))
{
    await ReverseLookupChecks.Run(Check);
    Console.WriteLine($"PASS {checks} reverse lookup simulations");
    return;
}
if(args.Contains("--special34")){
    await HazardChecks.Online(Check,cache);
    Console.WriteLine($"PASS {checks} specialty data checks");
    return;
}
if(args.Length==2 && args[0]=="--sample34"){
    HazardChecks.Samples(Check,args[1]);
    Console.WriteLine($"PASS {checks} dated replays");
    return;
}
if(args.Contains("--maps34")){
    await UpdateChecks.MapsLive(Check,cache);
    Console.WriteLine($"PASS {checks} live map checks");
    return;
}
if(args.Contains("--34") || args.Length==0){
    await UpdateChecks.Run(Check);
    HazardChecks.Offline(Check);
    Console.WriteLine($"PASS {checks} integration core assertions");
    if(args.Contains("--34"))return;
}
if(args.Contains("--stages"))
{
    StageChecks.Run(Check,args.Contains("--partial"));
    Console.WriteLine($"PASS {checks} scene assertions");
    return;
}
if (!args.Contains("--motion") && !args.Contains("--places"))
{
    await ForecastChecks.Run(Check);
    Console.WriteLine($"PASS {checks} hourly forecast assertions");
    if (args.Contains("--hourly")) return;
}
MotionChecks.Run(Check);
if(args.Contains("--motion")){Console.WriteLine($"PASS {checks} motion assertions");return;}
var offline = new WeatherService(cache, new HttpClient(new Offline()));
var online = new WeatherService(cache);
await PlaceChecks.Run(offline,Check,args.Contains("--pilot"));
if(args.Contains("--places")){Console.WriteLine($"PASS {checks} motion and geography assertions");return;}
Check(city.Label == "武汉 · 湖北 · 中国", "city label");
Check(city.Key == "30.58333_114.26667", "culture-invariant key");
Check((await offline.SearchAsync("武汉市")).First() == city, "suffix");
Check((await offline.SearchAsync("WuHan")).First() == city, "pinyin");
Check((await offline.SearchAsync("武汉")).First() == city, "Chinese");
Check((await offline.SearchAsync("西")).Length > 1, "partial");
Check((await online.SearchAsync("")).Length == WeatherService.Popular.Count, "empty search");
Check(WeatherService.Direction(360) == "北风" && WeatherService.Direction(315) == "西北风"
    && WeatherService.Direction(90) == "东风", "wind directions");
Check(WeatherService.Describe(97) == "强雷雨" && WeatherService.Describe(61) == "小雨", "WMO");
Check(await offline.ReadCacheAsync(city) == null, "fresh cache miss");
try { await offline.GetAsync(city); throw new Exception("error expected"); }
catch (HttpRequestException) { checks++; }
try { await offline.SearchAsync("Madrid"); throw new Exception("search error expected"); }
catch (HttpRequestException) { checks++; }
var w = await online.GetAsync(city);
Check(!w.IsCached && w.Hours.Length == 48 && w.Days.Length == 7, "live weather");
Check(w.Days.First().Date == w.Time.Date && w.TimeZone == "Asia/Shanghai", "Wuhan date");
Check(w.Hours.First().Time.Hour == w.Time.Hour && w.Hours[0].Temperature == w.Temperature, "current hour");
Check(w.Hours[^1].Time - w.Hours[0].Time == TimeSpan.FromHours(47), "last hour");
Check(w.Days[^1].Date - w.Days[0].Date == TimeSpan.FromDays(6), "last day");
Check(w.Days.All(d => d.High >= d.Low && d.Sunrise < d.Sunset), "sun, high and low");
Console.WriteLine($"{city.Label} {w.Time:yyyy-MM-dd HH:mm} {w.Temperature} °C {WeatherService.Describe(w.Code)} {WeatherService.Direction(w.WindDirection)} {w.WindSpeed} km/h {w.VisibilityKm} km {w.Pressure} hPa");
var cached = await offline.GetAsync(city);
Check(cached.IsCached && cached.Time == w.Time && cached.Hours.SequenceEqual(w.Hours), "cache fallback");
Check(await offline.ReadCacheAsync(WeatherService.Popular[1]) == null, "city isolation");
try { await offline.GetAsync(city, new CancellationToken(true)); throw new Exception("cancel expected"); }
catch (OperationCanceledException) { checks++; }
var path = Directory.GetFiles(cache, "*.json").Single();
var valid = await File.ReadAllBytesAsync(path);
Check(w.MorningIndex>=0 && w.Hours[w.MorningIndex].Time==w.Time.Date.AddDays(1).AddHours(8),"next morning");
Check(w.DateTag(w.Time.Date.AddDays(2))=="后天" && !cached.DateTag(w.Time.Date.AddDays(1)).Contains("明"),"unambiguous date tags");
var shortResponse=JsonNode.Parse(valid)!;
var timeline=shortResponse["hourly"]!["time"]!.AsArray();
int startIndex=timeline.TakeWhile(t=>t!.GetValue<long>()<=shortResponse["current"]!["time"]!.GetValue<long>()).Count()-1;
var speedForecast=shortResponse["hourly"]!["wind_speed_10m"]!.AsArray();
speedForecast[startIndex+1]=null;
shortResponse["hourly"]!["temperature_2m"]![startIndex+24]=null;
var legacy=WeatherService.Parse(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(shortResponse),city,DateTimeOffset.UtcNow,true);
Check(legacy.Hours.Length==24 && double.IsNaN(legacy.Hours[1].WindSpeed),"legacy horizon and true wind gap");
Check((legacy with {Time=w.Time.Date,Hours=legacy.Hours.Select((h,i)=>h with{Time=w.Time.Date.AddHours(i)}).ToArray()}).MorningIndex==-1,"early legacy morning absent");
var polar = JsonNode.Parse(valid)!["daily"]!;
int todayIndex=w.Timeline!.Today;
var midnight = polar["time"]![todayIndex]!.GetValue<long>();
polar["sunrise"]![todayIndex] = midnight;
foreach (long sunSeconds in new long[] { 0, 86400 })
{
    polar["sunset"]![todayIndex] = midnight + sunSeconds;
    var day = WeatherService.Parse(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(polar.Root),
        city, DateTimeOffset.UtcNow, false).Days[0];
    Check(day.Sunrise == null && day.Sunset == null, "polar daily boundaries");
}
await File.WriteAllTextAsync(path, "{\"current\":{}}");
Check(await offline.ReadCacheAsync(city) == null, "incomplete response");
await File.WriteAllTextAsync(path, "{");
Check(await offline.ReadCacheAsync(city) == null, "corrupted file");
var denied = new WeatherService(path, new HttpClient(new Fixed(valid)));
Check(!(await denied.GetAsync(city)).IsCached, "write failure still shows live data");
var cities = await online.SearchAsync("London");
Check(cities.Any(c => Math.Abs(c.Latitude - 51.51) < 0.1), "London geocoding");
Check((await online.SearchAsync("Madrid")).Any(c => Math.Abs(c.Latitude - 40.42) < .1), "uncatalogued geocoding");
var tokyo = (await online.SearchAsync("东京")).First();
Check(Math.Abs(tokyo.Latitude - 35.69) < .15, "Tokyo geocoding");
Console.WriteLine($"{cities.First().Label} | {tokyo.Label}");
var overseas = await online.GetAsync(cities.First(c => Math.Abs(c.Latitude - 51.51) < 0.1));
Check(overseas.TimeZone == "Europe/London" && overseas.Time.Date == overseas.Days[0].Date, "overseas dates");
Console.WriteLine($"{overseas.City.Name} {overseas.Time:yyyy-MM-dd HH:mm} {overseas.TimeZone} {overseas.Temperature} °C {WeatherService.Describe(overseas.Code)}");

Check(SceneWeather.Menu.Length==10 && SceneWeather.Menu.Select(x=>x.Key).Distinct().Count()==10, "ten unique presets");
var noon=w.Time.Date.AddHours(12);
var dayTime=w with { Time=noon,IsDay=true,Code=0 };
foreach(var item in new (int code,bool day,string key)[]{
    (0,true,"day"),(0,false,"night"),(1,true,"day"),(2,true,"cloud"),(2,false,"cloudnight"),
    (3,true,"overcast"),(3,false,"cloudnight"),(45,true,"fog"),(48,false,"fog"),
    (51,true,"rain"),(61,false,"rain"),(67,true,"rain"),(77,false,"snow"),(80,false,"rain"),
    (85,true,"snow"),(86,false,"snow"),(95,true,"storm"),(99,false,"storm")})
{
    var scene=SceneWeather.Live(dayTime with{Code=item.code,IsDay=item.day});
    Check(scene.Key==item.key && scene.IsDay==item.day,"scene "+item);
}
var morning=dayTime with { Time=w.Days[0].Sunrise!.Value.AddMinutes(30) };
var evening=dayTime with { Time=w.Days[0].Sunset!.Value.AddMinutes(-39) };
Check(SceneWeather.Live(morning) is { Key:"dusk", Morning:true },"sunrise");
Check(SceneWeather.Live(evening) is { Key:"dusk", Morning:false },"sunset");
Check(SceneWeather.Live(evening with{Code=95}).Key=="storm","storm before dusk");
Check(SceneWeather.Live(dayTime with{Code=0,Precipitation=0,Hours=w.Hours.Select(h=>h with{RainChance=98}).ToArray()}).Key=="day","future precipitation cannot start rain");

var model=JsonNode.Parse(valid)!;
var reading=model["current"]!;
reading["apparent_temperature"]=null;
reading["wind_speed_10m"]=null;
reading.AsObject().Remove("wind_direction_10m");
reading["uv_index"]=null;
reading["visibility"]=null;
reading["precipitation"]=null;
var partial=WeatherService.Parse(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(model),city,DateTimeOffset.UtcNow,false);
Check(!partial.HasFeels && !partial.HasWind && !partial.HasDirection && double.IsNaN(partial.Precipitation),"nullable observations");
var neutral=SceneWeather.Live(partial);
Check(neutral.WindText.Contains("暂无") && WindField.Velocity(neutral.Speed,neutral.Direction)==System.Numerics.Vector2.Zero,"missing is not calm");
Check(double.IsFinite(neutral.VisibilityKm) && double.IsFinite(neutral.Precipitation) && double.IsFinite(neutral.Uv),"neutral motion defaults");
Check(Outfit.Choose(neutral with {Temperature=20}).Layer==Clothing.Shirt,"missing feels falls back to air temperature");
foreach (var value in new (double degrees,Clothing layer)[]{
    (-30,Clothing.Parka),(-5,Clothing.Parka),(-.01,Clothing.Parka),(0,Clothing.Jacket),(5,Clothing.Jacket),(9.99,Clothing.Jacket),
    (10,Clothing.Windbreaker),(14,Clothing.Windbreaker),(17.99,Clothing.Windbreaker),(18,Clothing.Shirt),
    (22,Clothing.Shirt),(25.99,Clothing.Shirt),(26,Clothing.Summer),(30,Clothing.Summer),(43,Clothing.Summer)})
    Check(Outfit.Choose(SceneWeather.Demo("day",value.degrees)).Layer==value.layer,"wardrobe "+value);
foreach (var boundary in new[]{0,10,18,26})
{
    var upper=Outfit.Choose(SceneWeather.Demo("day",boundary+2)).Layer;
    var lower=Outfit.Choose(SceneWeather.Demo("day",boundary-2)).Layer;
    Check(Outfit.Choose(SceneWeather.Demo("day",boundary-.8),upper).Layer==upper,"hysteresis down "+boundary);
    Check(Outfit.Choose(SceneWeather.Demo("day",boundary+.7),lower).Layer==lower,"hysteresis up "+boundary);
    Check(Outfit.Choose(SceneWeather.Demo("day",boundary-1),upper).Layer==lower,"cross down "+boundary);
    Check(Outfit.Choose(SceneWeather.Demo("day",boundary+1),lower).Layer==upper,"cross up "+boundary);
}
Check(Outfit.Choose(SceneWeather.Demo("rain",12,29.9)) is { HasUmbrella:true,Hood:false },"umbrella");
Check(Outfit.Choose(SceneWeather.Demo("rain",22,30)) is { HasUmbrella:false,Hood:true },"hood");
Check(Outfit.Choose(SceneWeather.Demo("storm",9,3)).Hood,"storm hood");
Check(Outfit.Choose(SceneWeather.Demo("snow",30)) is { SnowBoots:true,Gloves:true,SunHat:false,Layer:Clothing.Jacket },"snow override");
Check(Outfit.Choose(SceneWeather.Demo("day",26,6)).SunHat && !Outfit.Choose(SceneWeather.Demo("day",26,50)).SunHat,"sunhat rules");
Check(!SceneWeather.Demo("day",2).Butterflies && SceneWeather.Demo("day",20).Butterflies,"seasonal flora");
Check(!SceneWeather.Demo("night",30).Birds && !SceneWeather.Demo("night",28).Flora,"no night wildlife");
Check(!SceneWeather.Demo("day",25,39).Birds && !SceneWeather.Demo("fog").Birds,"strong winds or fog");
Check(SceneWeather.Demo("rain",12,0).RainAmount==SceneWeather.Demo("rain",12,42).RainAmount,"rain independent of wind");

var field=new WindField();
Check(Math.Abs(WindField.Velocity(36,90).X+10)<.001,"east moves left");
Check(Math.Abs(WindField.Velocity(36,270).X-10)<.001,"west moves right");
Check(Math.Abs(WindField.Velocity(36,0).Y-10)<.001,"north towards viewer");
Check(Math.Abs(WindField.Velocity(36,180).Y+10)<.001,"south away from viewer");
Check(WindField.Velocity(.1,95).Length()==0 && WindField.Velocity(10,-1).Length()==0,"calm and unreported directions");
field.Update(SceneWeather.Demo("day",21,36,359));
field.Update(SceneWeather.Demo("day",21,36,1));
field.Advance(.3);
Check(Math.Abs(field.Wind.X)<.025 && field.Wind.Y>9.99,"359 to 1");
field.Update(SceneWeather.Demo("day",21,36,90),true);
field.Advance(1);
var mark=field.Time;
field.Update(SceneWeather.Demo("day",21,36,270));
Check(field.Time==mark && field.Wind.X<0 && field.Target.X>0 && field.Drift<0,"same sky does not reset time");
field.Advance(2);
Check(field.Wind.X>9.7 && field.Time==mark+2,"direction blends to new target");
field.Update(SceneWeather.Demo("day",21,0,0));
field.Advance(6);
Check(field.Power<.001 && Math.Abs(field.Side)<.001,"calm damping");
var strengths=new[]{0,2,7,15,30,62}.Select(speed=>{field.Update(SceneWeather.Demo("day",21,speed),true);return field.Power;}).ToArray();
Check(strengths.SequenceEqual(strengths.Order()) && strengths.Distinct().Count()==strengths.Length,"continuous response");

static double Rms(short[] b) => Math.Sqrt(b.Average(x=>((double)x*x)))/32768;
var synth=new NatureAudio(42);
var sound=new short[NatureAudio.Rate*2*3];
synth.Render(sound,SceneWeather.Demo("day"),false);
Check(sound.All(s=>s==0),"initial silence");
foreach (string key in new[]{"day","night","snow","rain","storm"})
{
    synth.Render(sound,SceneWeather.Demo(key),true);
    Check(Rms(sound) is >.001 and <.09 && sound.Max(x=>Math.Abs((int)x))<14000,"low-volume dynamic range "+key);
    Check(sound.Where((x,i)=>i%2==0 && x!=sound[i+1]).Count()>sound.Length/5,"stereo separation "+key);
    Console.WriteLine($"PCM {key} RMS {Rms(sound):F4}, peak {sound.Max(x=>Math.Abs((int)x))/32768d:F3}");
}
synth.Render(sound,SceneWeather.Demo("rain"),false);
Check(sound.Skip(8*960).All(x=>x==0),"fade to silent within 160ms");
var a=new NatureAudio(10);
var b=new NatureAudio(10);
var morningSong=new short[sound.Length];
var noBirds=new short[sound.Length];
a.Render(morningSong,SceneWeather.Demo("day",23,9),true);
b.Render(noBirds,SceneWeather.Demo("night",23,9),true);
Check(morningSong.Take(34000).SequenceEqual(noBirds.Take(34000)) && !morningSong.SequenceEqual(noBirds),"night disables bird calls");
var stereo=new NatureAudio();
var frames=new short[sound.Length];
for(int i=0;i<frames.Length;i+=960)
    stereo.Render(frames.AsSpan(i,960),SceneWeather.Demo("rain"),true);
new NatureAudio().Render(sound,SceneWeather.Demo("rain"),true);
Check(frames.SequenceEqual(sound),"no cracks at PCM buffer boundaries");
Console.WriteLine($"PASS {checks}");

sealed class Offline : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        => throw new HttpRequestException("offline");
}

sealed class Fixed(byte[] bytes) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
}
