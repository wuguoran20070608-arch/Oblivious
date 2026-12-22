using Oblivious.Core;
using System.Text.Json;
using System.Globalization;
internal static class HazardChecks
{
    public static void Offline(Action<bool,string> ok)
    {
        var history=HazardData.History();
        ok(history.Length==3 && history.All(h=>!h.Active && HazardData.SavedTrack(h)?.Length>0),"attributed local track archives");
        ok(HazardData.SavedTrack(history[0] with {Active=true})==null,"historical data cannot stand in for a current track");
        var frames=Enumerable.Range(0,13).Select(i=>new RadarFrame(i*600,"")).ToArray();
        var future=new Nowcast(7200,Enumerable.Range(0,25).Select(i=>new NowcastStep(7200+i*300,0)).ToArray());
        ok(future.JoinsFourHours(frames),"all 4 hours are covered");
        ok(!future.JoinsFourHours(frames.Where((f,i)=>i!=4).ToArray()),"missing radar");
        ok(!(future with {Steps=future.Steps[..^1]}).JoinsFourHours(frames),"short nowcast");
        ok(!(future with {Steps=future.Steps.Where((e,i)=>i!=9).ToArray()}).JoinsFourHours(frames),"interior missing");
        ok(!Nowcast.Candidate(30.57,114.3) && Nowcast.Candidate(59.91,10.75),"extent");
        ok(!HazardData.LightningArea(-6,110) && HazardData.LightningArea(60.15,24.9),"FMI envelope");
        ok(HazardData.Agency(WeatherService.Wuhan,30.5,114.3)==AlertAgency.None,"no misleading alerts");
        ok(HazardData.Agency(new("香港","","中国",22.32,114.17),22.32,114.17)==AlertAgency.Hko,"HK warning");
        ok(HazardData.Agency(new("深圳","","中国",22.55,114.1),22.55,114.1)==AlertAgency.None,"warning border");
        ok(HazardData.Agency(new("New York","","美国",40.7,-74),40.7,-74)==AlertAgency.Nws,"NWS");
        ok(Feeds.TileAddress(30.5,114.25,null).EndsWith("512/7/30.5000/114.2500/0/0_0.png"),"invariant address");
        using var bad=JsonDocument.Parse("""{"generated":90000,"host":"https://tilecache.rainviewer.com","radar":{"past":[{"time":89800,"path":"/v2/radar/A1"},{"time":89900,"path":"/v2/radar/../../test"},{"time":90000,"path":"/v2/radar/B2"}],"nowcast":[{"time":100000,"path":"/v2/radar/N0"}]}}""");
        ok(Feeds.RadarIndex(bad.RootElement,90000).Length==2,"restrict host/path and ignore predictions");
        try{Feeds.RadarIndex(bad.RootElement,99000);ok(false,"stale index");}catch(InvalidDataException){ok(true,"stale index");}
        try{Feeds.CheckTile([12,34,56]);ok(false,"reject corrupt tile");}catch(InvalidDataException){ok(true,"reject corrupt tile");}
        using var none=JsonDocument.Parse("""{"WCOLD":{"actionCode":"CANCEL","name":"cold","issueTime":"2026-01-05T11:00:00+08:00"}}""");
        ok(HazardData.Warnings(none.RootElement,AlertAgency.Hko,1800000000).Length==0,"cancelled alert");
        using var obs=JsonDocument.Parse("""{"properties":{"meta":{"updated_at":"2026-01-01T00:00:00Z","radar_coverage":"no coverage"}}}""");
        ok(Nowcast.Parse(obs.RootElement,1767225600).Steps.Length==0,"coverage is mandatory");
        try{
            HazardData.Strikes("<!DOCTYPE doc><doc/>"u8.ToArray(),new(WeatherService.Wuhan,"Asia/Shanghai"),0,1);
            ok(false,"XML processing restrictions");
        }catch(System.Xml.XmlException){ok(true,"DTD disabled");}
    }
    public static void Samples(Action<bool,string> ok,string path)
    {
        byte[] B(string file)=>File.ReadAllBytes(Path.Combine(path,file));
        JsonElement E(string file)=>JsonSerializer.Deserialize<JsonElement>(B(file));
        var radar=E("radar2.txt");
        var now=radar.GetProperty("generated").GetInt64();
        var index=Feeds.RadarIndex(radar,now);
        var n=Nowcast.Parse(E("osloNow.txt"),now);
        ok(n.Steps.Length>=20&&n.Continuous,"Oslo short-term");
        ok(index.Length==13 && index[^1].Time-index[0].Time==7200,"2 hours radar");
        ok(!n.JoinsFourHours(index),"actual forecast horizon is less than the required two hours after the radar endpoint");
        ok(Feeds.CheckTile(B("radarEurope.png")).Length>500,"actual PNG");
        var storms=HazardData.Storms(E("trialTC.txt"),now);
        var polo=storms.Single(x=>x.Id==1001325);
        var track=HazardData.Track(E("trialGeom.txt"),polo);
        ok(!polo.Active && track.Length==36,"GDACS archived segments");
        var nws=HazardData.Warnings(E("usevents.txt"),AlertAgency.Nws,now);
        ok(nws.Length>0 && nws.All(e=>e.Until>now),"active warning expiry");
        ok(HazardData.Warnings(E("usevents.txt"),AlertAgency.Nws,now+60*86400).Length==0,"no expired alerts");
        var hk=HazardData.Warnings(E("hkactive.txt"),AlertAgency.Hko,now);
        ok(hk.Single().Detail=="WCOLD","HK active");
        var area=new MapRegion(new("FMI","","",55.63,28.35),"Europe/Helsinki");
        var july=DateTimeOffset.Parse("2026-07-20T12:00:00Z",CultureInfo.InvariantCulture).ToUnixTimeSeconds();
        var strikes=HazardData.Strikes(B("fmijulbound.txt"),area,july,july+240);
        ok(strikes.Items.Length==2 && strikes.Items[0].Current==9,"two FMI flashes from 8 parameter rows");
        ok(HazardData.Strikes(B("fmijulbound.txt"),area,now-1800,now).Items.Length==0,"outside query time");
        Console.WriteLine($"radar {index.Length}, short {n.Steps.Length}, 4h {n.JoinsFourHours(index)}, NWS {nws.Length}, HK {hk.Length}, TC {polo.Name} {track.Length} lines, lightning {strikes.Items.Length} points.");
    }
    public static async Task Online(Action<bool,string> ok,string cache)
    {
        var source=new Feeds(cache);
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var token=timeout.Token;
        var radar=await source.RadarTimesAsync(token);
        ok(radar.Length>=1 && radar.Last().Time<=DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds(),"radar time");
        Console.WriteLine($"Radar past {radar.Length} frames, {DateTimeOffset.FromUnixTimeSeconds(radar[0].Time):O} to {DateTimeOffset.FromUnixTimeSeconds(radar[^1].Time):O}");
        var wh=new MapRegion(WeatherService.Wuhan,"Asia/Shanghai");
        var mask=await source.RadarPngAsync(wh,null,token);
        var png=await source.RadarPngAsync(wh,radar[^1],token);
        ok(mask.Length>100 && png.Length>100,"mask and radar");
        var near=await source.ShortAsync(59.91,10.75,token);
        Console.WriteLine($"MET Oslo {near.Steps.Length} frames, continuous {near.Continuous}, combined horizon 4h={near.JoinsFourHours(radar)}");
        ok(near.Steps.All(t=>t.Rate>=0),"precipitation rate");
        ok((await source.ShortAsync(30.6,114.3,token)).Steps.Length==0,"Wuhan never receives a Nordic extrapolation");
        var flash=await source.LightningAsync(new(new("Helsinki","","芬兰",60.17,24.94),"Europe/Helsinki"),token);
        Console.WriteLine($"FMI Helsinki {flash.Value.Items.Length} locations ({flash.Value.End-flash.Value.Start} s)");
        ok(flash.Value.End-flash.Value.Start==1800,"30m window");
        var us=await source.WarningsAsync(AlertAgency.Nws,34.1367,-118.66,token);
        var hk=await source.WarningsAsync(AlertAgency.Hko,22.317,114.17,token);
        Console.WriteLine($"HK alerts {hk.Value.Length}, US alerts {us.Value.Length}");
        ok(us.Value.All(p=>p.Until>DateTimeOffset.UtcNow.ToUnixTimeSeconds()) && hk.Value.All(p=>p.Issued>0),"time windows");
        var storms=await source.StormsAsync(token);
        Console.WriteLine($"GDACS TC (180d) {storms.Value.Length} records, {storms.Value.Count(s=>s.Active)} ongoing");
        if(storms.Value.FirstOrDefault() is {} s){
            var data=await source.TrackAsync(s,token);
            Console.WriteLine($"{s.Name}: {data.Value.Length} segments");
            ok(data.Value.All(p=>Math.Abs(p.X1)<=180 && Math.Abs(p.Y1)<=90),"path");
        }
    }
}
