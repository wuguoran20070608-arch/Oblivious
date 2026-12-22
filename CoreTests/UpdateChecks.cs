using System.Net;
using System.Text.Json;
using Oblivious.Core;
internal static partial class UpdateChecks
{
    internal static async Task Run(Action<bool,string> check)
    {
        City home=WeatherService.Wuhan;
        City shanghai=WeatherService.Popular[2];
        using var gate=new CityBatch();
        var a=gate.Start(home);var b=gate.Start(shanghai);var c=gate.Start(home);
        check(a.Token.IsCancellationRequested && b.Token.IsCancellationRequested && !gate.Accept(a.Version,home) && gate.Accept(c.Version,home),"A/B/A same-city generation guard");
        check(!gate.Accept(c.Version,shanghai),"isolate city");
        using var aq=JsonDocument.Parse("""{"current":{"time":1700000000,"us_aqi":95,"pm2_5":null,"pm10":28.2}}""");
        var sample=AirReading.Parse(aq.RootElement);
        check(sample.Index==95 && sample.Pm25==null && sample.Pm10==28.2 && sample.Ozone==null,"missing components");
        check(AirReading.Grade(50)=="优" && AirReading.Grade(51)=="中等" && AirReading.Grade(301)=="危险","US AQI bands");
        var start=new DateOnly(2026,12,21);
        var book=new DailyBook(start,start.AddDays(9));
        check(book.AddPack(home,"Asia/Shanghai") && book.HasClimate,"Wuhan ERA5 history");
        check(book.Normals[229].n==8 && book.Normals[228].n==30,"leap year sample counts");
        check(book.Rows.Values.All(d=>d.date<start && d.hi>=d.lo && d.mm>=0),"archive domain");
        var sparse=book.Copy();
        check(sparse.Covers(new(2024,1,1),new(2024,12,31)),"annual coverage including leap day");
        sparse.Rows.Remove(new(2024,2,29));
        check(!sparse.Covers(new(2024,1,1),new(2024,12,31)),"missing internal date with valid endpoints");
        check(!sparse.Covers(new(2024,2,29),new(2024,2,29)) && sparse.Covers(new(2024,3,1),new(2024,3,1)),"inclusive coverage");
        foreach(var city in WeatherService.Popular.Skip(1).Take(2)){
            var other=new DailyBook(start,start.AddDays(9));
            check(other.AddPack(city,"Asia/Shanghai") && other.Normals.Count==366 && other.Rows.Count==10958,"other grid years "+city.Name);
            check(other.Normals[101]!=book.Normals[101],"independent climatology "+city.Name);
        }
        check(!new DailyBook(start,start).AddPack(home,"America/New_York"),"time zone guard");
        var calendar=new CalendarData(book);
        for(int y=1991;y<=2027;y++)for(int m=1;m<=12;m++){
            var d=new DateOnly(y,m,1);
            var shown=CalendarData.DisplayDates(d);
            var month=calendar.Month(d);
            var s=Summary.From(month);
            check(shown.Length is 35 or 42 && shown[0].DayOfWeek==DayOfWeek.Monday && shown.Count(x=>x.Month==m)==DateTime.DaysInMonth(y,m),"month "+d);
            check(s.Dry+s.Wet+s.Missing==month.Length && month.All(x=>x.Date.Month==m),"counts "+d);
        }
        check(calendar.Get(book.Last).Kind==Basis.Missing && calendar.Get(book.Last.AddDays(1)).Kind==Basis.Climate,"no normal in gap");
        DateCell Field(double? n)=>new(start,Basis.Forecast,5,2,3,n,n==null?null:n>=.1?1:0,1);
        var threshold=Summary.From([Field(0),Field(.099),Field(.1),Field(null)]);
        check(threshold is {Dry:2,Wet:1,Missing:1,TempCount:4},"rain threshold and missing denominator");
        var wetDays=Summary.From([Field(1),Field(2)]);
        check(wetDays is {Dry:0,Wet:2,Missing:0},"all wet");
        var dryDays=Summary.From([Field(0),Field(0)]);
        check(dryDays is {Dry:2,Wet:0,Missing:0},"all dry");
        var climate=Field(0) with {Kind=Basis.Climate,WetFraction=.45};
        check(Summary.From([climate,climate]).Wet==1,"sum probabilities before rounding");
        var series=new Series(book);
        var june=series.Range(2026,6);
        var stats=Series.Summary(june,false);
        check(Math.Abs(june.Rows.Sum(x=>x.mm??0)-165.7)<1e-6 && stats[2].Max==37.9 &&
            Math.Round(stats[2].Average!.Value,2)==5.52 && series.Info(june,false)[0].Period=="6月27日","June independent check");
        check(Math.Abs(Series.Summary(june,true)[0].Max!.Value-92.3)<1e-8 && stats[2]==Series.Summary(june,true)[2],"unit scope");
        var feb=series.Range(2024,2);
        check(feb.Rows.Length==29 && Math.Round(feb.Rows.Sum(x=>x.mm??0),1)==189.8 &&
            Math.Round(feb.Rows.Sum(x=>x.rain??0),1)==172.7 && Math.Round(feb.Rows.Sum(x=>x.snow??0),2)==11.97,"February rain/snow/total units");
        foreach(var window in new[]{june,feb,series.Range(0,0)})for(int water=0;water<3;water++){
            var points=series.Plot(window,1,water,true,false);
            for(int i=1;i<points.Length;i++){
                check(!points[i].Upper.HasValue || points[i].Upper>=points[i-1].Upper,"cumulative monotone and gaps");
            }
        }
        var replacement=new Daily(new DateOnly(2026,6,1),-1,-2,null,null,null,null,source:Basis.Archive);
        book.Merge([replacement]);
        check(book.Rows[replacement.date].source==Basis.History,"archive cannot override reanalysis");
        var gap=new DailyBook(start,start.AddDays(1));
        gap.Rows.Add(start,replacement with {date=start,source=Basis.Forecast});
        var edge=new Series(gap);
        check(!edge.Range(0,0).Rows.Any() && edge.Range(2027,1).Rows.Length==0,"future excluded and no fake month");
        check(edge.Info(edge.Range(0,0),false).All(x=>x.Period=="—"),"missing rankings");
        check(edge.Plot(edge.Range(2026,12),0,0,false,false).All(p=>p.AvgUpper==null),"missing normals");
        await ClimateCacheChecks(check, home, book);
        await CacheChecks(check,home);
        await CheckCooldown(check,home);
        await RunMapChecks(check);
    }

    private static async Task ClimateCacheChecks(Action<bool,string> check, City city, DailyBook source)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "checks", Guid.NewGuid().ToString("N"));
        var path = ClimateStore.FileName(dir, city, "Asia/Shanghai");
        var rows = source.Rows.Values.Where(d => d.date.Year is >= 1991 and <= 2020).ToArray();
        check(Path.GetFileName(path) == "normal-30.50-114.25-AsiaShanghai.gz", "normal cache legacy filename");
        check(ClimateStore.Complete(rows) && !ClimateStore.Complete(rows.Skip(1).ToArray()), "normal complete period");
        var book = new DailyBook(source.Today, source.Last);
        check(!ClimateStore.ReadInto(path, book, default), "normal cache miss");
        check(await ClimateStore.SaveAsync(path, rows, default), "write compressed normal cache");
        var bytes = await File.ReadAllBytesAsync(path);
        check(ClimateStore.ReadInto(path, book, default) && book.HasClimate && book.Rows.Count == 10958 &&
              book.Normals[229].n == 8, "read compressed normal cache");
        var invalid = rows.ToArray();
        invalid[1] = invalid[0];
        check(!await ClimateStore.SaveAsync(path, invalid, default), "reject duplicate normal day");
        invalid[1] = null!;
        check(!ClimateStore.Complete(invalid), "reject missing normal entry");
        using var sourceStop = new CancellationTokenSource();
        sourceStop.Cancel();
        try { await ClimateStore.SaveAsync(path, rows, sourceStop.Token); check(false, "must cancel write"); }
        catch (OperationCanceledException) { check(true, "cancel normal write"); }
        try { ClimateStore.ReadInto(path, book, sourceStop.Token); check(false, "must cancel read"); }
        catch (OperationCanceledException) { check(true, "cancel normal read"); }
        var retained = await File.ReadAllBytesAsync(path);
        check(bytes.SequenceEqual(retained) && Directory.GetFiles(Path.GetDirectoryName(path)!).Length == 1,
              "interrupted writes retain previous copy");
        await File.WriteAllBytesAsync(path, bytes[..(bytes.Length / 2)]);
        var untouched = new DailyBook(source.Today, source.Last);
        check(!ClimateStore.ReadInto(path, untouched, default) && untouched.Rows.Count == 0, "discard truncated climate archive");
    }

    private sealed class Handler:HttpMessageHandler
    {
        internal int Requests;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Interlocked.Increment(ref Requests);
            await Task.Delay(20,token);
            return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""{"current":{"us_aqi":53,"time":1700000000}}""")};
        }
    }
    private static async Task CacheChecks(Action<bool,string> check, City city)
    {
        var dir=Path.Combine(AppContext.BaseDirectory,"checks",Guid.NewGuid().ToString("N"));
        var handler=new Handler();
        using var client=new HttpClient(handler);
        var service=new Feeds(dir,client);
        var both=await Task.WhenAll(service.AirAsync(city,default),service.AirAsync(city,default));
        check(both.All(x=>x.Value.Index==53 && !x.Stale) && handler.Requests==1,"duplicate AQI flight");
        await service.AirAsync(WeatherService.Popular[2],default);
        check(handler.Requests==2,"independent cache");
        using var cancel=new CancellationTokenSource();
        cancel.Cancel();
        try{await service.AirAsync(city,cancel.Token);check(false,"cancel required");}
        catch(OperationCanceledException){check(true,"no cache after cancellation");}
        check(handler.Requests==2,"no external refresh after cancellation");
        using var duringParse=new CancellationTokenSource();
        int count=Directory.GetFiles(Path.Combine(dir,"Cache","Weather34")).Length;
        try{
            await service.ReadAsync("https://example.invalid/test",TimeSpan.Zero,TimeSpan.Zero,
                _=>{duringParse.Cancel();return "must not persist";},duringParse.Token);
            check(false,"response committed after cancellation");
        }catch(OperationCanceledException){
            check(Directory.GetFiles(Path.Combine(dir,"Cache","Weather34")).Length==count,
                "cancellation during parse leaves no file");
        }
    }
    internal static async Task MapsLive(Action<bool,string> check,string cache)
    {
        var source=new Feeds(cache);
        foreach(var city in new[]{WeatherService.Wuhan,WeatherService.Popular[2]}){
            var map=await source.RegionAsync(city,"Asia/Shanghai",DateTimeOffset.UtcNow.ToUnixTimeSeconds(),default);
            Console.WriteLine($"{city.Name} {map.Times.Length}h {map.Region.Points.Length} points {map.Lines.Count} terrain layers {map.Region.Districts.Count} districts {map.Captured:O}");
            check(map.Times.Length>=230 && map.Cities[0].name==city.Name && map.Lines.Count>=2,"real coverage");
            for(int l=0;l<=8;l++)check(double.IsFinite(map.Value(city.Longitude,city.Latitude,l,map.Initial)),"hourly field "+l);
            if(city==WeatherService.Wuhan){
                var (grid,stale)=await source.AirGridAsync(map,default);
                map.SetAir(grid,stale);
                check(map.AirReady && map.LastAir<map.Times.Length && map.LastAir>=map.Initial,"actual AQI range");
                var count=Directory.GetFiles(Path.Combine(cache,"Cache","Weather34")).Length;
                var warm=await source.RegionAsync(city,"Asia/Shanghai",DateTimeOffset.UtcNow.ToUnixTimeSeconds(),default);
                check(warm.Captured.ToUnixTimeSeconds()==map.Captured.ToUnixTimeSeconds() && count==Directory.GetFiles(Path.Combine(cache,"Cache","Weather34")).Length,"cache reuse");
            }
        }
    }
    private static Task RunMapChecks(Action<bool,string> check)
    {
        foreach(var city in new[]{WeatherService.Wuhan,WeatherService.Popular[2],new City("Oslo","","",59.91,10.75),new City("New York","","",40.7128,-74.006)}){
            var region=new MapRegion(city,city.Country=="中国"?"Asia/Shanghai":"Europe/Oslo");
            var vectors=region.ReadVectors();
            check(vectors.Count>=2 && (city==WeatherService.Wuhan)==vectors.ContainsKey("motorway"),"regional vectors "+city.Name);
            check(region.Points.Length==region.Labels.Length+63 && region.Contains(city.Longitude,city.Latitude),"region center");
            check(Math.Abs(MapRegion.Latitude(MapRegion.Mercator(city.Latitude))-city.Latitude)<1e-7,"Mercator inverse");
        }
        check(MapRegion.Wrap(-181)==179 && MapRegion.Wrap(180)==-180,"antimeridian");
        var demo=new MapRegion(WeatherService.Wuhan,"Asia/Shanghai");
        var points=demo.Points.Select((p,i)=>new MapSample(p.Lon,p.Lat,p.Name,Enumerable.Range(0,11)
            .Select(k=>new[]{k==10?(i%2==0?359f:1f):(float)i,float.NaN}).ToArray())).ToArray();
        var map=new RegionalForecast(demo,[],[1800000000,1800003600],points,1800000000,DateTimeOffset.UtcNow,false);
        for(int j=demo.Labels.Length;j<points.Length;j++){
            var point=points[j];
            for(int layer=0;layer<9;layer++)
                check(Math.Abs(map.Value(point.lon,point.lat,layer,0)-j)<1e-6,"sample interpolation");
            check(double.IsNaN(map.Value(point.lon,point.lat,1,1)),"missing frame");
        }
        var angle=map.Value(demo.X+.13,demo.City.Latitude,10,0);
        check(angle>357 || angle<3,"circular wind interpolation");
        check(double.IsNaN(map.Value(0,0,0,0)) && double.IsNaN(map.Value(demo.X,demo.City.Latitude,0,5)),"clip coverage");
        return Task.CompletedTask;
    }
}
