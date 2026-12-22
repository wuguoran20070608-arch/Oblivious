using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Oblivious.Core;
using Windows.Foundation;

namespace Oblivious;
public sealed partial class MainWindow
{
    private readonly CityBatch _batch = new();
    private Feeds _feeds=null!;
    private CancellationToken _cityToken;
    private long _epoch;
    private bool _airStarted, _airBusy, _viewPending;
    private FeedResult<AirReading>? _air;

    private bool LoadSecondary =>
#if VERIFY
        Environment.GetEnvironmentVariable("OB_SUITES") is "graphics" or "display" or "integrated" or "extras" or "maps" or "history" or "trends" or "mapstress" or "special";
#else
        !App.OfflineTest;
#endif

    private void SetupExtensions()
    {
#if VERIFY
        if (!TryUseIsolatedWeather())
#endif
        {
            _feeds = new(_vm.Storage, cooldown: _vm.Data.Cooldown);
        }
        Scroller.ViewChanged+=(_,e)=> {
            StopHiddenMap();
            if(!e.IsIntermediate)QueueViewport();
        };
        Scroller.SizeChanged+=(_,_)=>QueueViewport();
        More.SizeChanged+=(_,_)=>QueueViewport();
        SetupCalendar();
        SetupAtlas();
    }
    private void StopExtensions()
    {
        _batch.Dispose();
        CloseAtlas();
    }
    private void StartExtensions(Weather weather,bool changed)
    {
        (_epoch,_cityToken)=_batch.Start(weather.City);
        if (changed) _air=null;
        _airStarted=_airBusy=false;
        _detailDrawn=null;
        StartCalendar(weather,changed);
        StartAtlas(weather,changed);
        QueueViewport();
    }
    private void LayoutExtensions()
    {
        LayoutCalendar();
        LayoutAtlas();
        QueueViewport();
    }
    partial void RegisterAdditionalSections()
    {
        _sections.Add(new("天气详细信息","\uE9D9",DetailSection,()=>_tiles.FirstOrDefault()?.Button));
        RegisterAtlas();
        RegisterCalendar();
    }
    private bool NearSection(FrameworkElement view,double pad=430)
    {
        if(_closed || _minimized || !view.IsLoaded || view.Visibility!=Visibility.Visible || view.ActualHeight<=0 ||
            Scroller.ViewportHeight<=0 || _vm.Report==null || More.Visibility!=Visibility.Visible)return false;
        var top=view.TransformToVisual(Page).TransformPoint(new Point(0,0)).Y-Scroller.VerticalOffset;
        return top<Scroller.ViewportHeight+pad && top+view.ActualHeight>-pad;
    }
    private void StopHiddenMap()
    {
        if(!_closed && !_atlasFull && WeatherMap.InViewport && !NearSection(MapHost,0))WeatherMap.Viewport(false);
    }
    private void QueueViewport()
    {
        if(_closed || _viewPending)return;
        _viewPending=true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,()=>{
            _viewPending=false;
            if(_closed || _vm.Report==null)return;
            var active=LoadSecondary && !_minimized && !_loading;
            if(active && !_airStarted && NearSection(DetailSection))_ = LoadAir();
            UpdateAtlasViewport(active);
            UpdateCalendarViewport(active);
        });
    }
    private async Task LoadAir()
    {
        if(_vm.Report is not {} report || _airBusy || _closed)return;
        _airStarted=_airBusy=true;
        var token=_cityToken;
        var version=_epoch;
        DrawDetails();
        try{
            var value=await _feeds.AirAsync(report.City,token);
            if(_batch.Accept(version,report.City))_air=value;
        }
        catch(Exception ex)when(Feeds.Recoverable(ex)){
            if(_batch.Accept(version,report.City))_air=null;
        }
        finally{
            if(_batch.Accept(version,report.City)){
                _airBusy=false;
                DrawDetails();
            }
        }
    }
    private void JumpToHour(Control sender,int date,ForecastMetric metric)
    {
        if(_vm.Report==null || !NavReady || date<0 || date>=_timeline.Dates.Length || _timeline.Dates[date].Range.Count==0)return;
        ++_navSequence; _navPinned=_navTarget=-1;
        DismissSearch();
        SaveHourPosition(sender,fromDashboard:true);
        _list=false; _metric=metric; _shortRain=false;
        if (date==_timeline.Today)ToCurrent();
        else SelectDate(date);
        RevealForecastPanel(true);
        var cell=_hourPool.ElementAtOrDefault(SelectedColumn)?.Button;
        cell?.Focus(FocusState.Programmatic);
    }
    partial void SetupCalendar();
    partial void StartCalendar(Weather weather,bool changed);
    partial void LayoutCalendar();
    partial void RegisterCalendar();
    partial void UpdateCalendarViewport(bool active);
    partial void SetupAtlas();
    partial void StartAtlas(Weather weather,bool changed);
    partial void LayoutAtlas();
    partial void RegisterAtlas();
    partial void UpdateAtlasViewport(bool active);
    partial void CloseAtlas();
}
