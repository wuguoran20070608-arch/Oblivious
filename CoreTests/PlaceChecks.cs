using Oblivious.Core;

internal static class PlaceChecks
{
    public static async Task Run(WeatherService service,Action<bool,string> check,bool pilot)
    {
        var all=PlaceIndex.All;
        check(PlaceIndex.Children("武汉").Count()==13,"13 districts in Wuhan");
        check(all.Select(x=>x.Code).Distinct().Count()==all.Count,"unique codes");
        check(all.Select(x=>x.City.Id).Distinct().Count()==all.Count,"unique places");
        check(all.Select(x=>x.City.Key).Distinct().Count()==all.Count,"distinct forecast coordinates");
        int[] counts=[13,16,16,11,9,13,20,37,11,13,9,16];
        check(WeatherService.Popular.Select(c=>PlaceIndex.Children(c.Name).Count()).SequenceEqual(counts),
            "district counts per city");
        check(all.Count(e=>e.WholeCity)==12 && all.Count==196,"12 cities + 184 districts");
        var transport=new NoNetwork();
        var requests=new WeatherService(Path.Combine(AppContext.BaseDirectory,"disabled"),new HttpClient(transport));
        foreach(var e in all)
        {
            var c=e.City;
            if(!pilot || e.Code is "420106" or "420111" or "420116")
                check(File.Exists(e.ImageFile),e.Code+" image");
            var q=e.Parent+e.District;
            var matches=await service.SearchAsync(q);
            check(matches.Contains(c),q+" searchable offline");
            if(e.WholeCity)continue;
            var match=PlaceIndex.Locate(c.Latitude,c.Longitude,30);
            check(match.Certain?.DistrictCode==e.Code, c.Name+" sample point, found "+
                string.Join(",",match.Candidates.Select(x=>x.Name)));
            check(PlaceIndex.Restore(c with {Latitude=3,Longitude=4})==c,"restore "+e.Code);
            check(PlaceIndex.Restore(c with {DistrictCode=null})==c,"3.0 shared settings "+e.Code);
            check((await service.SearchAsync(e.Pinyin)).Contains(c),"pinyin "+e.Pinyin);
            check(PlaceIndex.Boundaries[e.Code].Rings.All(r=>r.Length>=6 && r.Length%2==0),"valid rings "+e.Code);
            check((await service.SearchAsync(e.Landmark)).Contains(c),"symbol "+e.Landmark);
            check(e.Horizon==0 || e.Horizon is >=.5f and <=.95f, "waterline "+e.Code);
            check(e.Focus is >=.45f and <=.95f,"focus "+e.Code);
            try { await requests.GetAsync(c); } catch (HttpRequestException) { }
            var expected=FormattableString.Invariant($"latitude={c.Latitude:F5}&longitude={c.Longitude:F5}&");
            check(transport.Uri?.Query.Contains(expected)==true,"representative forecast coordinate "+e.Code);
        }
        foreach (string term in new[]{"洪山","洪山区","hongshan","hongshanqu","武汉市洪山区","武汉 · 洪山区",
            "HUST","wuhan hongshan","华中科技大学","华科","湖北省武汉市洪山区","湖北武汉洪山","武汉 · 洪山区 · 华中科技大学"})
            check((await service.SearchAsync(term))[0].DistrictCode=="420111","match "+term);
        var ambiguous=await service.SearchAsync("光谷");
        check(ambiguous.Any(c=>c.DistrictCode=="420111") && ambiguous.Any(c=>c.DistrictCode=="420115") &&
            PlaceIndex.NeedsChoice("光谷",ambiguous),"Optics Valley requires confirmation");
        check(!PlaceIndex.NeedsChoice("武汉",await service.SearchAsync("武汉")),"city enter");
        check(PlaceIndex.Locate(30.514,114.414,50).Certain?.DistrictCode=="420111","HUST campus");
        check(PlaceIndex.Locate(30.5445,114.2976,50).Certain?.DistrictCode=="420106","Yellow Crane Tower");
        check(PlaceIndex.Locate(31.20,114.27,50).Certain?.DistrictCode=="420116","Huangpi hills");
        foreach(var (lat,lon,id) in new (double,double,string)[] {
            (39.916,116.3975,"110101"), (39.925,116.3835,"110102"), (31.2397,121.4998,"310115"),
            (31.2365,121.484,"310101"), (23.108,113.319,"440105"), (22.533,114.055,"440304"),
            (30.243,120.14,"330106"), (30.667,104.055,"510105"), (29.563,106.58,"500103"),
            (29.72,106.645,"500157"), (32.0643,118.8483,"320102"), (34.218,108.959,"610113"),
            (28.185,112.932,"430104"), (39.11,117.201,"120101") })
            check(PlaceIndex.Locate(lat,lon,35).Certain?.DistrictCode==id,"independent landmark "+id);
        // A fix beside Zhongshan East Road is inside Xuanwu but the uncertainty circle
        // crosses the boundary with Qinhuai. The mausoleum sample above is well inside.
        var museumEdge=PlaceIndex.Locate(32.041,118.821,35);
        check(museumEdge.Certain==null && museumEdge.Candidates.Any(c=>c.DistrictCode=="320102") &&
            museumEdge.Candidates.Any(c=>c.DistrictCode=="320104"),"border near Nanjing museum");
        var yubei=await service.SearchAsync("重庆渝北区");
        check(yubei.Length==2 && PlaceIndex.NeedsChoice("重庆渝北区",yubei),"former Yubei spans two districts");
        check((await service.SearchAsync("南京市鼓楼区"))[0].DistrictCode=="320106","Nanjing Gulou");
        check((await service.SearchAsync("长沙县"))[0].DistrictCode=="430121","Changsha County");
        check((await service.SearchAsync("浦东新区"))[0].DistrictCode=="310115","Pudong");
        foreach(var (q,code) in new[]{("长沙县","430121"),("changshaxian","430121"),("西湖","330106"),
            ("wuhanshihongshanqu","420111"),("钱塘","330114"),("黄浦区","310101"),
            ("广州市黄埔区","440112"),("上海黄浦","310101"),("xi'anshi","610100"),("成都市都江堰市","510181")})
        {
            var choices=await service.SearchAsync(q);
            check(choices.Length>0 && PlaceIndex.For(choices[0])?.Code==code && !PlaceIndex.NeedsChoice(q,choices),"exact "+q);
        }
        check((await service.SearchAsync("苏州")).First().Name=="苏州","Suzhou city before Suzhou Creek");
        foreach(string q in new[]{"光谷","huangpu","江干区","鼓楼","汉口"})
            check(PlaceIndex.NeedsChoice(q,await service.SearchAsync(q)),"confirm ambiguous "+q);
        check(PlaceIndex.Locate(30.51,114.414,17000) is {Certain:null,Coarse:true,Candidates.Length:>1},"coarse geolocation");
        check(PlaceIndex.Locate(30.514,114.414,20,FixSource.Approximate) is {Certain:null,Coarse:true,Candidates.Length:>=1},
            "coarse source always requires confirmation");
        check(PlaceIndex.Locate(double.NaN,115,40).Certain==null,"invalid geolocation");
        check(PlaceIndex.Locate(35.68,139.7,20) is {Certain:null,Candidates.Length:0},"outside coverage");
        CheckLocationDecisions(check);
        var a=PlaceIndex.Boundaries["420111"];
        var b=PlaceIndex.Boundaries["420106"];
        var border=Enumerable.Range(0,a.Rings[0].Length/2).Select(i=>(lon:a.Rings[0][2*i]/1e5,lat:a.Rings[0][2*i+1]/1e5))
            .First(pt=>b.Test(pt.lon,pt.lat,40).Near);
        check(PlaceIndex.Locate(border.lat,border.lon,20) is {Certain:null,Candidates.Length:>=2},"ambiguity at border");
        var sample=new DistrictShape("0","holes",0,0,[[0,0, 500000,0, 500000,500000, 0,500000],
            [200000,200000, 300000,200000, 300000,300000, 200000,300000],
            [600000,0, 700000,0, 700000,100000, 600000,100000]]);
        check(!sample.Test(2.5,2.5,50).Inside && sample.Test(1,2,45).Inside && sample.Test(6.3,.4,35).Inside,"islands and holes");
        var blend=new SceneBlend();
        var startView=SceneWeather.Demo("day") with { Landscape=all.Single(p=>p.Code=="420111") };
        var to=startView with { Landscape=all.Single(p=>p.Code=="420106") };
        blend.Set(startView,true);int first=blend.Target;
        blend.Set(to,true);blend.Advance(.16);
        check(blend.InFlight && first!=blend.Target && blend.Weight(first)>.4f && blend.Weight(blend.Target)>.4f,"same weather place change");
        blend.Set(startView,true);blend.Advance(.4);
        check(!blend.InFlight && first==blend.Target && blend.Weight(first)==1,"restore original before fade ends");
        check(transport.Count==184,"exactly one request per district with fake handler");
        Console.WriteLine($"Places OK: {all.Count(e=>e.WholeCity)} cities and {all.Count(e=>!e.WholeCity)} districts");
    }

    private static void CheckLocationDecisions(Action<bool,string> check)
    {
        static AreaMatch Wuhan(double accuracy, FixSource source = FixSource.Measured) =>
            PlaceIndex.Locate(30.514,114.414,accuracy,source);
        var city = WeatherService.Wuhan;
        var precise = Wuhan(50);
        check(precise is { Outcome: LocationOutcome.District, Certain.DistrictCode: "420111" } &&
            precise.Certain == PlaceIndex.For(precise.Certain)?.City, "L1 return only a canonical district");
        check(Wuhan(20, FixSource.Approximate) is { Outcome: LocationOutcome.CityChoices, Certain: null }
            rough && rough.Cities.SequenceEqual([city]), "L1 IP or obscured result never auto-selects");
        var edge = PlaceIndex.Locate(32.041,118.821,35);
        check(edge is { Outcome: LocationOutcome.DistrictChoices, Certain: null } &&
            edge.Cities.Single().Name == "南京", "L2 border includes the whole parent city");
        var nearby = PlaceIndex.Locate(30.51,114.414,17000);
        check(nearby is { Certain: null, Outcome: LocationOutcome.CityChoices, Candidates.Length: 8 } &&
            nearby.Cities.SequenceEqual([city]), "L3 17km retains eight optional districts");
        check(Wuhan(46000) is { Certain: null, Outcome: LocationOutcome.CityChoices, Candidates.Length: 0 }
            broad && broad.Cities.SequenceEqual([city]), "L3 46km is a city suggestion only");
        var border = PlaceIndex.Locate(22.55,113.96,46000);
        check(border is { Certain: null, Outcome: LocationOutcome.CityChoices, Candidates.Length: 0, Cities.Length: 2 } &&
            border.Cities.Select(c => c.Name).ToHashSet().SetEquals(["广州","深圳"]) &&
            border.Cities.All(c => c.DistrictCode == null && c == PlaceIndex.CityEntry(c.Name)?.City),
            "L4 cross-city suggestions are unique directory entries");
        foreach (var accuracy in new[] {3000,3001,25000,25001,50000,50001})
        {
            var match = Wuhan(accuracy);
            check(match.Coarse == (accuracy > 3000) && (match.Candidates.Length > 0) == (accuracy <= 25000),
                $"L5 district precision limit {accuracy}");
            check(accuracy switch
            {
                3000 => match.Outcome is LocationOutcome.District or LocationOutcome.DistrictChoices,
                <=50000 => match.Certain == null && match.Cities.SequenceEqual([city]),
                _ => match is { Certain: null, Cities.Length: 0, Outcome: LocationOutcome.UnknownCity }
            }, $"L5 city precision limit {accuracy}");
            check(Wuhan(accuracy, FixSource.Approximate).Certain == null, $"L5 coarse source {accuracy}");
        }
        check(PlaceIndex.Locate(32.041,118.821,3000) is { Certain: null, Outcome: LocationOutcome.DistrictChoices },
            "L5 threshold does not override boundary uncertainty");
        check(PlaceIndex.All.Where(e => !e.WholeCity).Any(e =>
            PlaceIndex.Locate(e.City.Latitude,e.City.Longitude,3000).Certain == e.City),
            "L5 3000m eligible if interior");
        foreach (var invalid in new[] { double.NaN,double.NegativeInfinity,double.PositiveInfinity,-1d,0d })
            check(Wuhan(invalid) is { Outcome: LocationOutcome.Invalid, Coarse: false, Certain: null, Cities.Length: 0 },
                "L6 invalid accuracy is not coarse");
        foreach (var (lat,lon) in new[] {(91d,0d),(-91d,0d),(0d,181d),(0d,-181d),(double.NaN,0d),(0d,double.NaN)})
            check(PlaceIndex.Locate(lat,lon,50).Outcome == LocationOutcome.Invalid,"L6 invalid position");
        check(Wuhan(5,FixSource.NotCurrent) is { Outcome: LocationOutcome.UnknownCity, Certain: null, Cities.Length: 0 },
            "L6 default and unknown source yield no city suggestion");
        check(PlaceIndex.Locate(35.68,139.7,50).Outcome == LocationOutcome.OutsideCoverage, "L6 outside coverage");
        check(PlaceIndex.Locate(35.68,139.7,50,FixSource.Approximate).Outcome == LocationOutcome.UnknownCity,
            "L6 approximate outside coverage");
        var fringe = Enumerable.Range(0,150).Select(i => (Lat:30.5, Lon:114.5+i*.01))
            .First(p => PlaceIndex.Boundaries.Values.All(shape => !shape.Test(p.Lon,p.Lat,0).Inside) &&
                        PlaceIndex.Boundaries.Values.Any(shape => shape.Test(p.Lon,p.Lat,17000).Near));
        check(PlaceIndex.Locate(fringe.Lat,fringe.Lon,17000) is
            { Outcome: LocationOutcome.UnknownCity, Candidates.Length: 0, Cities.Length: 0 },
            "L6 overlapping circle with unsupported centre cannot suggest city");
    }

    private sealed class NoNetwork:HttpMessageHandler
    {
        public Uri? Uri {get;private set;}
        public int Count {get;private set;}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Uri=request.RequestUri;
            Count++;
            throw new HttpRequestException("Capture only");
        }
    }
}
