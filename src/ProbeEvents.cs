#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Oblivious.Core;
using Windows.Foundation;
using System.Net.Http;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

public sealed partial class AtlasView
{
    internal Task TestEvent(AtlasMode which)=>OpenExtra(which);
    internal AtlasMode TestMode=>Mode;
    internal int TestEvents=>observations.Length;
    internal bool TestBusy=>EventBusy.IsActive;
    internal int TestLocation=>eventPosition;
    internal int TestRadarCount=>radarCount;
    internal int TestLines=>extra?.StrokeCount??0;
    internal int TestWarningCount=>warnings.Length;
    internal int TestStormCount=>storms.Length;
    internal bool IsCovered=>RadarCovers(place.lon,place.lat);
    internal bool IsMask=>extra?.Coverage?.Length==1048576;
    internal bool HasPixels=>extra?.RadarPixels?.Length==1048576;
    internal bool HasRadarEcho=>observations.Any(t=>t.Pixels is {} pixels && pixels.Any(v=>v!=0));
    internal string TestSubtitle=>EventHeading.Text+" "+EventSummary.Text;
    internal Button TestExitExtra=>ToForecast;
    internal Button TestEventPlay=>EventPlay;
    internal bool TestOverlap=>Search.Visibility==Visibility.Visible && Search.ActualWidth>0 &&
        Search.TransformToVisual(Scene).TransformPoint(new Point(0,0)).X <Tools.ActualWidth+14;
    internal void TestChooseEvent(int i)=>EventChoice.SelectedIndex=i;
    internal void TestNextEvent(int i)=>NextExtra(i);
    internal void OpenLayers()=>Advanced.Flyout.ShowAt(Advanced);
    internal void HideLayers()=>Advanced.Flyout.Hide();
}
public sealed partial class MainWindow
{
    private async Task CheckExtra34(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _vm.Prefs.AutoRefresh=false;Theme34(true);
        await Size34(resize,1180);
        int section=_sections.FindIndex(s=>s.Anchor==MapHost);
        await Route34(section);
        await WaitAtlas34();
        var map=WeatherMap;
        await Press34(map.TestExpand,450);
        map.TestSelect(6);await Task.Delay(300);
        Ensure34(!map.TestOverlap,"no overlap with five-character layer");
        map.OpenLayers();await Task.Delay(480);
        await shot("advanced-menu",Root);map.HideLayers();await Task.Delay(350);
        var original=(map.SelectedLayer,map.SelectedFrame);
        foreach(var mode in new[]{AtlasMode.Warnings,AtlasMode.Nowcast,AtlasMode.Lightning}){
            int before=_feeds.HttpRequests;
            await map.TestEvent(mode);await Task.Delay(210);
            Ensure34(map.TestSubtitle.Contains("暂未覆盖") && before==_feeds.HttpRequests,"Wuhan "+mode+" explicitly out of coverage and no query");
        }
        await shot("coverage",Root);
        await map.TestEvent(AtlasMode.Radar);await Task.Delay(440);
        Ensure34(map.TestMode==AtlasMode.Radar && map.IsMask && map.TestRadarCount>1 && map.HasPixels,"radar: "+map.TestSubtitle+" covered "+map.IsCovered+" echo "+map.HasRadarEcho);
        await shot("radar",Root);
        int old=map.TestLocation,requests=_feeds.HttpRequests;
        await Press34(map.TestEventPlay,1750);await Press34(map.TestEventPlay);
        Ensure34(old!=map.TestLocation && requests==_feeds.HttpRequests && !map.Running,"animation uses loaded radar tiles");
        Ensure34(map.TestEvents==map.TestRadarCount,"no invented extrapolation in Wuhan");
        await map.TestEvent(AtlasMode.Storms);await Task.Delay(500);
        Ensure34(map.TestMode==AtlasMode.Storms && map.TestStormCount>0 && map.TestLines>0,"plotted GDACS "+map.TestLines+" "+map.TestSubtitle);
        await shot("tropical",Root);
        if(map.TestStormCount>1){
            map.TestChooseEvent(1);await Task.Delay(150);
            for(int i=0;i<280&&map.TestBusy;i++)await Task.Delay(100);
            await Task.Delay(280);
            Ensure34(map.TestMode==AtlasMode.Storms && !map.TestBusy && map.TestLines>0,"second TC event "+map.TestSubtitle);
        }
        await Size34(resize,492,716);await shot("tropical-small",Root);
        await Press34(map.TestExitExtra,380);
        Ensure34(map.TestMode==AtlasMode.Forecast && original==(map.SelectedLayer,map.SelectedFrame),"return from professional layers");
        Ensure34(EscapeView(),"return to dashboard");
        await Size34(resize,1076);
        async Task Go(City city){
            await Route34(0);
            await LoadCityAsync(city);
            await Task.Delay(420);
            Ensure34(_vm.Report!.City.Id==city.Id,"switch to "+city.Name);
            await Route34(section);await WaitAtlas34();
            Ensure34(map.TestMode==AtlasMode.Forecast && map.Region!.Region.City.Id==city.Id,"state reset on navigation");
        }
        await Go(new City("香港","香港","中国",22.3193,114.1694));
        await map.TestEvent(AtlasMode.Warnings);await Task.Delay(400);
        Ensure34(!map.TestSubtitle.Contains("未更新") && !map.TestSubtitle.Contains("暂未覆盖"),"Hong Kong warnings "+map.TestWarningCount+" "+map.TestSubtitle);
        await shot("warnings",Root);
        await Go(new City("赫尔辛基","","芬兰",60.1699,24.9384));
        await map.TestEvent(AtlasMode.Lightning);
        Ensure34(map.TestSubtitle.Contains("闪电观测"),"FMI "+map.TestSubtitle);
        await shot("lightning",Root);
        await map.TestEvent(AtlasMode.Nowcast);
        if(map.TestEvents==0){
            Probe.Write("No MET rate at Helsinki, checking Oslo regional forecast");
            await Go(new City("奥斯陆","","挪威",59.91,10.75));
            await map.TestEvent(AtlasMode.Nowcast);
        }
        Ensure34(map.TestEvents>1 && map.TestSubtitle.Contains("mm/h"),"MET point series "+map.TestEvents+" "+map.TestSubtitle);
        map.TestNextEvent(4);await shot("met-point",Root);
        int index=map.TestLocation;
        await Press34(map.TestEventPlay,1650);
        Ensure34(index!=map.TestLocation && map.Running,"MET playback");
        await Route34(0);await Task.Delay(350);
        Ensure34(!map.Running && !map.InViewport,$"professional layer stops offscreen: running={map.Running} visible={map.InViewport} top={Scroller.VerticalOffset} near={NearSection(MapHost,0)}");
        await Go(new City("特里尔","","德国",49.75,6.64));
        await map.TestEvent(AtlasMode.Radar);await Task.Delay(500);
        Ensure34(map.IsMask && map.IsCovered && map.HasPixels,"Europe radar "+map.TestRadarCount+" frames, echo "+map.HasRadarEcho);
        await shot("radar-europe",Root);
        var previous=map.TestEvent(AtlasMode.Storms);
        map.TestSelect(3);await previous;
        Ensure34(map.TestMode==AtlasMode.Forecast && map.SelectedLayer==3,"late overlay ignored");
        _feeds=new Feeds(Path.Combine(Probe.Dir,"extra-offline"),new HttpClient(new OfflineLink()));
        map.Present(map.Region!,_feeds,_cityToken,false);
        await map.TestEvent(AtlasMode.Storms);await Task.Delay(300);
        Ensure34(map.TestSubtitle.Contains("历史记录") && map.TestLines>0,"archived tracks always dated on failure");
        await map.TestEvent(AtlasMode.Radar);
        Ensure34(map.TestSubtitle.Contains("未更新") && !map.HasPixels,"failed radar is independent");
        map.TestSelect(0);await Task.Delay(210);
        Ensure34(map.TestMode==AtlasMode.Forecast && map.TestRead.Contains("°C") && _searchOpenEvents==0,"base layer recovered, no search flash");
        Probe.Write($"PASS {_checks34} specialty layer assertions");
    }
}
#endif
