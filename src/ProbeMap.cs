#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Diagnostics;
using System.Numerics;
using System.Net.Http;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

public sealed partial class AtlasView
{
    internal readonly List<double> Samples=[];
    internal readonly List<double> FlowCosts=[];
    internal readonly List<(double seconds, int layer, int frame, double cost)> Frames=[];
    internal Stopwatch? PlaybackClock;
    partial void OnDraw(double ms)
    {
        Samples.Add(ms);
        if (PlaybackClock is { } clock) Frames.Add((clock.Elapsed.TotalSeconds, layer, frame, ms));
    }
    internal bool TestWind=>windLayer!=null && !windFallback && breeze.IsEnabled;
    internal Button TestPlay=>Play;
    internal Button TestExpand=>Expand;
    internal Button TestReturn=>Back;
    internal Button TestPlus=>Plus;
    internal Button TestHome=>Home;
    internal Button TestPlace(int id)=>placeButtons[id];
    internal Button TestLayer(int id)=>layerButtons[id];
    internal string TestInfo=>LayerMessage.Text;
    internal string TestRead=>Reading.Text+Unit.Text;
    internal string TestStamp=>Saved.Text;
    internal bool TestStrip=>ToolFrame.Visibility==Visibility.Visible;
    internal bool TestRail=>Rail.Visibility==Visibility.Visible;
    internal bool TestHasImage=>Surface.Source!=null;
    internal bool TestKeyboard=>!Search.IsSuggestionListOpen;
    internal double TestZoom=>atlas.Scale;
    internal Vector2 TestCenter=>atlas.Center;
    internal void TestPan()=>atlas.Pan(new(109,103));
    internal void TestPick()=>Select(atlas.Pick(new((float)Scene.ActualWidth*.33f, (float)Scene.ActualHeight*.33f)),false);
    internal void TestSingle(bool one)=>Range(one);
    internal void TestSelect(int id)=>SetLayer(id);
    internal void TestStep(int count)=>Step(count);
    internal int TestRange=>Last-First+1;
    internal void TestSearch(string name)=>Submit(name);
    internal void TestSetPlay(bool on)=>SetPlay(on);
    internal void TestReadTime(double t)=>Time.Value=t;
    internal string Stats(){
        if(Samples.Count==0)return "no draws";
        var s=Samples.Order().ToArray();
        return $"draws {s.Length}, mean {s.Average():F2} ms, p50 {s[s.Length/2]:F2} ms, p95 {s[(int)(s.Length*.95)]:F2} ms, max {s[^1]:F2} ms";
    }
}
public sealed partial class MainWindow
{
    private async Task WaitAtlas34(){
        for(int i=0;i<600&&(!_mapAttempted||_mapBusy);i++)await Task.Delay(100);
        await Task.Delay(470);
        Ensure34(WeatherMap.HasForecast && !_mapBusy && WeatherMap.Region?.Region.City.Id==_vm.Report?.City.Id,
            "regional data "+_vm.Report?.City.Name+" • "+WeatherMap.TestStamp+" • "+WeatherMap.Status);
        Ensure34(WeatherMap.TestHasImage && WeatherMap.Samples.Count>0,"real Win2D "+WeatherMap.Stats());
    }
    private async Task StressAtlas34(){
        var map=WeatherMap;
        await Press34(map.TestExpand,500);
        Ensure34(map.Expanded && map.InViewport,"expanded in viewport");
        await AwaitReview(() => !_loading && !_mapBusy && !_airBusy && !_historyBusy && !_normalsBusy,
            "map prefetch did not settle", 3000);
        using var p=Process.GetCurrentProcess();
        int[] seq=[2,2,0,1,3,4,5,6,7,8];
        int start=_feeds.HttpRequests;
        map.Samples.Clear();
        map.FlowCosts.Clear();
        var watch=map.PlaybackClock=Stopwatch.StartNew();
        Probe.Write($"STRESS_START {DateTimeOffset.Now:O} feeds={start} process={p.Id}");
        for(int i=0;i<30;i++){
            int active=seq[i%seq.Length];
            map.TestSelect(active);map.TestSetPlay(true);
            int before=map.Samples.Count;
            while(watch.Elapsed.TotalSeconds<60*(i+1))await Task.Delay(500);
            if(active==2)Ensure34(map.TestWind && map.FlowCosts.Count>0,"active wind sprites");
            p.Refresh();
            Probe.Write($"{DateTimeOffset.Now:O} minute {i+1}, layer {active}, frame {map.SelectedFrame} private {p.PrivateMemorySize64/1048576} MiB, resident {p.WorkingSet64/1048576} MiB, managed {GC.GetTotalMemory(false)/1048576} MiB, feeds {_feeds.HttpRequests}, {map.Stats()}");
            Ensure34(map.Running && map.InViewport && map.Samples.Count>=before+40,"live minute "+(i+1));
        }
        map.TestSetPlay(false);
        map.PlaybackClock=null;
        watch.Stop();
        File.WriteAllLines(Path.Combine(Probe.Dir,"frames.csv"),new[]{"ElapsedSeconds,Layer,Frame,DrawMs"}.Concat(
            map.Frames.Select(s=>FormattableString.Invariant($"{s.seconds:F3},{s.layer},{s.frame},{s.cost:F3}"))));
        var flows=map.FlowCosts.Order().ToArray();
        if(flows.Length>0)Probe.Write($"wind frames {flows.Length}, p50 {flows[flows.Length/2]:F3} ms, p95 {flows[(int)(.95*flows.Length)]:F3} ms");
        Ensure34(_feeds.HttpRequests==start,"no network during repeated playback");
        Ensure34(watch.Elapsed>=TimeSpan.FromMinutes(30) && _searchOpenEvents==0,"30 minutes active playback");
        Probe.Write($"PASS {_checks34} stress, {watch.Elapsed:g}, {map.Stats()}");
    }
    private async Task CheckMap34(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _vm.Prefs.AutoRefresh=false;Theme34(true);
        await Size34(resize,1180);
        int section=_sections.FindIndex(s=>s.Anchor==MapHost);
        await Route34(section);
        await WaitAtlas34();
        var map=WeatherMap;
        if(Environment.GetEnvironmentVariable("OB_SUITES")=="mapstress"){await StressAtlas34();return;}
        var initial=map.Region!;
        var old=_vm.Prefs.Current;
        var stars=_vm.Prefs.Stars.ToArray();
        Ensure34(initial.Region.HasDetailed && initial.Region.City.Id==Wuhan.Id && initial.Cities.Length>=13,"Wuhan vectors and district observations");
        Ensure34(map.SelectedFrame==initial.Initial && map.TestRead.Contains("°C") && map.TestStrip,"initial temperature");
        await shot("map-card",Root);
        await Size34(resize,1012);
        Ensure34(Math.Abs(MapHost.ActualWidth-940)<1,"compact map reference width");
        await shot("region-940",MapHost);
        await Size34(resize,1180);
        await Route34(section);
        int calls=_feeds.HttpRequests;
        _vm.Prefs.Fahrenheit=true;LayoutExtensions();await Task.Delay(170);
        Ensure34(map.TestRead.Contains("°F") && calls==_feeds.HttpRequests,"local units, no HTTP");
        _vm.Prefs.Fahrenheit=false;LayoutExtensions();
        double y=Scroller.VerticalOffset;
        await Press34(map.TestExpand,450);
        Ensure34(_atlasFull && !NavReady && map.TestRail && !Scroller.IsEnabled && map.InViewport && MapOverlay.Child==map,"same-window full map");
        await shot("map-full",Root);
        double oldZoom=map.TestZoom;
        await Press34(map.TestPlus,260);
        Ensure34(map.TestZoom>oldZoom,"zoom in");
        map.TestPan();
        Ensure34(map.TestCenter.Length()>2,"pan");
        map.TestPick();await Task.Delay(280);
        Ensure34(map.SelectedName=="地图选点" && old==_vm.Prefs.Current && _vm.Prefs.Stars.SequenceEqual(stars),"temporary pin, no changes to home and favorites");
        await Press34(map.TestHome);
        Ensure34(map.TestCenter.Length()<.01,"home");
        await Press34(map.TestPlace(2));
        Ensure34(map.SelectedName==initial.Cities[2].name,"nearby list selection");
        map.TestSearch(initial.Cities[3].name);
        Ensure34(map.SelectedName==initial.Cities[3].name && map.TestKeyboard,"in-map location search");
        for(int i=0;i<10;i++){
            if(map.TestStrip)await Press34(map.TestLayer(i),300);
            else map.TestSelect(i);
            if(i==9)for(int j=0;j<400&&!initial.AirReady;j++)await Task.Delay(100);
            Ensure34(map.SelectedLayer==i && !map.TestRead.Contains('—') && string.IsNullOrEmpty(map.TestInfo),
                Layer.List[i].Title+" "+map.TestRead+" "+map.TestInfo);
            if(i is 2 or 9)await shot("map-layer-"+i,Root);
        }
        Ensure34(initial.AirReady && map.TestRange==initial.LastAir+1 && map.TestRange<initial.Times.Length,"air limited to available time");
        map.TestSelect(1);map.TestSingle(true);
        Ensure34(map.TestRange==24,"local single day");
        int now=map.SelectedFrame; map.TestStep(24);
        Ensure34(map.SelectedFrame==now,"single-day wrap");
        map.TestSingle(false);
        map.TestReadTime(5);await Task.Delay(160);
        Ensure34(map.TestRange==initial.Epochs.Length && map.SelectedFrame==5,"ten-day slider");
        int before=_feeds.HttpRequests;
        await Press34(map.TestPlay,1850);
        await Press34(map.TestPlay,190);
        Ensure34(!map.Running && map.SelectedFrame>5 && _feeds.HttpRequests==before,"play pause with no additional data requests");
        int chosen=map.SelectedFrame;
        Ensure34(EscapeView(),"Esc returns");await Task.Delay(650);
        Ensure34(!_atlasFull && !map.Expanded && map.SelectedFrame==chosen && map.SelectedLayer==1 && Math.Abs(Scroller.VerticalOffset-y)<2,$"time, layer, scroll restored {Scroller.VerticalOffset}/{y}");
        await Size34(resize,492,710);
        await Route34(section);
        Ensure34(!map.TestStrip,"compact picker");
        await shot("map-slim",Root);
        await Press34(map.TestExpand);
        Ensure34(!map.TestRail && map.Expanded && map.TestKeyboard,"compact full");
        await shot("map-expanded-slim",Root);await Press34(map.TestReturn);
        await Press34(map.TestPlay,720);await Route34(0);await Task.Delay(450);
        int idle=map.Samples.Count;await Task.Delay(1100);
        Ensure34(!map.Running && !map.InViewport && idle==map.Samples.Count,"stop drawing and playing when scrolled out");
        await Size34(resize,1060);
        SetPreview("day");await Task.Delay(230);SetPreview(null);
        Ensure34(_vm.Report?.City.Id==initial.Region.City.Id && map.Region==initial,"scene independent");
        await LoadCityAsync(Popular[2]);await Task.Delay(370);
        Ensure34(_vm.Report?.City.Name=="上海" && !map.HasForecast,"old map detached on change to Shanghai");
        await Route34(section);await WaitAtlas34();
        Ensure34(!map.Region!.Region.HasDetailed && !map.Region.Cities.Any(c=>c.name=="洪山区") && map.SelectedName=="上海","no Wuhan point or terrain in Shanghai");
        await shot("map-shanghai",Root);
        _feeds=new Feeds(Probe.Dir,new HttpClient(new OfflineLink()));
        await LoadAtlas();
        Ensure34(map.HasForecast && map.Region!.Region.City.Name=="上海" && _feeds.HttpRequests==0,"offline replay from valid cached chunks");
        var offline=new Feeds(Path.Combine(Probe.Dir,"NoMap"),new HttpClient(new OfflineLink()));
        _feeds=offline;
        await LoadAtlas();
        Ensure34(map.TestInfo.Contains("更新失败") && map.Region!.Region.City.Name=="上海","failed refresh keeps explicitly labelled same-city map");
        await Route34(0);await LoadCityAsync(Wuhan);await Task.Delay(250);
        await Route34(section);
        for(int i=0;i<100&&_mapBusy;i++)await Task.Delay(50);
        Ensure34(!map.HasForecast && map.Status.Contains("暂不可用"),"no cache under offline test has no fake forecast");
        await shot("map-offline",Root);
        Ensure34(_searchOpenEvents==0,"no dashboard suggestion flash");
        Probe.Write($"PASS {_checks34} map checks, {map.Stats()}");
    }
}
#endif
