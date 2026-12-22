using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Oblivious.Core;
namespace Oblivious;

public sealed partial class MainWindow
{
    private bool _atlasFull,_mapAttempted,_mapBusy;
    private double _mapScroll;

    partial void RegisterAtlas() => _sections.Add(new("天气地图","\uE707",MapHost,()=>WeatherMap.NavigationTarget));
    partial void SetupAtlas(){
        WeatherMap.ExpandRequested+=full=>ShowFullAtlas(full);
        WeatherMap.RetryRequested+=()=>{if(!_mapBusy&&!_loading)_=LoadAtlas();};
    }
    partial void StartAtlas(Weather weather,bool changed){
        if(changed)WeatherMap.Clear(weather.City.Name);
        _mapAttempted=_mapBusy=false;
    }
    partial void LayoutAtlas(){
        if(WeatherMap==null || _closed)return;
        MapHost.Height=(Root.ActualWidth<660?540:584)+Math.Round(146*(TextScale-1));
        WeatherMap.Appearance(_vm.Prefs.Fahrenheit,InteractiveMotion,Dark,Contrast,TextScale);
    }
    partial void UpdateAtlasViewport(bool active){
        bool on=active && (_atlasFull || NearSection(MapHost,0));
        WeatherMap.Viewport(on);
        if(active && !_mapAttempted && (_atlasFull||NearSection(MapHost,220)))_ = LoadAtlas();
        else if(on && _mapBusy && !WeatherMap.HasForecast)WeatherMap.LoadingState(true);
    }
    private async Task LoadAtlas(){
        if(_closed || _mapBusy || _vm.Report is not {} weather)return;
        _mapBusy=_mapAttempted=true;
        bool loading=true;
        long version=_epoch;
        var token=_cityToken;
        WeatherMap.LoadingState(true);
        try{
            var data=await _feeds.RegionAsync(weather.City,weather.TimeZone,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),token);
            if(!_batch.Accept(version,weather.City))return;
            WeatherMap.Present(data,_feeds,token,_vm.Prefs.Fahrenheit);
            loading=false;
        }catch(Exception e)when(Feeds.Recoverable(e) || e is System.Runtime.InteropServices.COMException){
            if(_batch.Accept(version,weather.City))
                WeatherMap.LoadingState(false,e is ArgumentOutOfRangeException?"当前投影暂未覆盖极区":
                    weather.City.Name+" 的区域预报暂不可用，"+ForecastHint(e));
#if VERIFY
            if(!token.IsCancellationRequested)Probe.Write("Map feed: "+e.Message);
#endif
        }finally{
            if(_batch.Accept(version,weather.City)){
                _mapBusy=false;
                if(!loading)QueueViewport();
            }
        }
    }
    private void ShowFullAtlas(bool full,bool restore=true){
        if(_atlasFull==full || _closed || (full && !WeatherMap.HasForecast))return;
        DismissSearch();
        if(_navOpen)CloseWeatherNav(false);
        ++_navSequence;_navPinned=_navTarget=-1;
        _atlasFull=full;
        if(full){
            _mapScroll=Scroller.VerticalOffset;
            MapHost.Child=null;
            MapOverlay.Child=WeatherMap;
            MapOverlay.Visibility=Visibility.Visible;
            Scroller.IsEnabled=false;Scroller.Opacity=0;
        }else{
            MapOverlay.Child=null;
            MapOverlay.Visibility=Visibility.Collapsed;
            MapHost.Child=WeatherMap;
            Scroller.IsEnabled=true;Scroller.Opacity=1;
        }
        WeatherMap.ExpandedState(full);
        SyncPrecipitationMotion();
        SyncWeatherNav();CheckViewport();
        QueueViewport();
        if(!restore)return;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,()=>{
            if(_closed || _atlasFull!=full || !WeatherMap.HasForecast)return;
            if(full)WeatherMap.FocusInMap();
            else{
                WeatherMap.NavigationTarget.Focus(FocusState.Programmatic);
                Scroller.ChangeView(null,Math.Min(_mapScroll,Scroller.ScrollableHeight),null,true);
            }
        });
    }
    partial void CloseAtlas()=>WeatherMap.DisposeView();
}
