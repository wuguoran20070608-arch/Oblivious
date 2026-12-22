using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Oblivious.Core;

namespace Oblivious;
public sealed partial class MainWindow
{
    private sealed record TimeBookmark(long Instant, bool Rolling, ForecastMetric Metric,
        bool List, bool Expanded, long? QuarterTime, bool[] Comparison, bool Pinned,
        int FirstDate, Control? Sender, double Scroll, double ListScroll, bool FromDashboard);
    private TimeBookmark? _returnToHour;
    private void SetUpHourNavigation()
    {
        var wind=new KeyboardAccelerator{Key=VirtualKey.M,Modifiers=VirtualKeyModifiers.Control};
        wind.Invoked+=(_,e)=>e.Handled=GoToMorning();
        Root.KeyboardAccelerators.Add(wind);
        var back = new KeyboardAccelerator { Key = VirtualKey.Left, Modifiers = VirtualKeyModifiers.Menu };
        back.Invoked += (_,e) => e.Handled = EscapeView();
        Root.KeyboardAccelerators.Add(back);
        BackHour.Click+=(_,_)=>RestoreHour();
        Search.PreviewKeyDown+=(_,e)=>
        {
            if(e.Key==VirtualKey.Escape && DismissSearch())e.Handled=true;
        };
    }
    private bool DismissSearch()
    {
        var hadPopup=Search.IsSuggestionListOpen || _searchRequest is {IsCancellationRequested:false};
        ++_searchSession;
        _searchRequest?.Cancel();
        _suggested="";
        Search.IsSuggestionListOpen=false;
        Search.ItemsSource=null;
        return hadPopup;
    }
    private bool EscapeView()
    {
        if(DismissSearch())return true;
        if(_options.IsOpen || _places.IsOpen || _wardrobe.IsOpen || _dayPopup.IsOpen ||
            SceneMenu.IsOpen || SkyPicker.IsDropDownOpen)return false;
        if(_atlasFull){
            if(!WeatherMap.CloseFloating())ShowFullAtlas(false);
            return true;
        }
        if(_navOpen){CloseWeatherNav(_navKeyboard);return true;}
        if(RestoreHour())return true;
        if (_preview!=null) { ExitDemo(true); return true; }
        if (_pinned) { _pinned=false; _hovered=-1; UpdateReading(); return true; }
        return false;
    }
    private void SaveHourPosition(Control? caller,bool fromDashboard=false)
    {
        if(_returnToHour!=null && !fromDashboard)return;
        _returnToHour = new TimeBookmark(_timeline.Samples[_selectedHour].Instant, _rolling,
            _metric, _list, _expandedList, _shortRain ? _timeline.ShortRain[_quarterIndex].Instant : null,
            (bool[])_compare.Clone(), _pinned, _firstDate, caller, Scroller.VerticalOffset, HourScroller.HorizontalOffset, fromDashboard);
    }
    private bool GoToMorning(Control? caller=null)
    {
        if (_closed || _atlasFull || _vm.Report == null || _timeline.TomorrowMorning < 0 || _hourPool.Count == 0) return false;
        ++_forecastNavigation;
        caller ??= FocusManager.GetFocusedElement(Root.XamlRoot) as Control;
        DismissSearch();
        SaveHourPosition(caller);
        _list = _rolling = _shortRain = false;
        _pinned = true; _hovered = -1;
        _metric = ForecastMetric.Wind;
        _selectedHour = _timeline.TomorrowMorning;
        _dayIndex = _timeline.DateOf(_selectedHour);
        RevealDate(); DrawHours(); ReadingFeedback();
        var tile = _hourPool[SelectedColumn].Button;
        tile.Focus(FocusState.Keyboard);
        double y = HourlyCard.TransformToVisual(Scroller).TransformPoint(new Windows.Foundation.Point(0,0)).Y;
        if (y < 0 || y+HourlyCard.ActualHeight > Scroller.ActualHeight)
            HourlyCard.StartBringIntoView(new BringIntoViewOptions { AnimationDesired=InteractiveMotion,VerticalAlignmentRatio=.45 });
        // The native suggestion popup can reclaim focus one dispatch later.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,()=>
        {
            if(_closed || _returnToHour==null || _metric!=ForecastMetric.Wind || _selectedHour!=_timeline.TomorrowMorning)return;
            DismissSearch();
            if(tile.FocusState!=FocusState.Keyboard)tile.Focus(FocusState.Keyboard);
        });
        return true;
    }

    private bool RestoreHour()
    {
        if (_returnToHour is not {} back || _vm.Report == null) return false;
        int generation=++_forecastNavigation;
        _returnToHour = null;
        int target = _timeline.Find(back.Instant);
        _selectedHour = target < 0 ? _timeline.Current : target;
        _rolling = (back.Rolling || target < 0) && _timeline.Rolling.Contains(_selectedHour);
        _dayIndex = _rolling ? _timeline.Today : _timeline.DateOf(_selectedHour);
        _firstDate = back.FirstDate; _metric = back.Metric;
        _list = back.List; _expandedList = back.Expanded;
        _shortRain = back.QuarterTime.HasValue && _timeline.ShortRain.Length == 16 && !_vm.Report.IsCached;
        int quarter = _shortRain ? Array.FindIndex(_timeline.ShortRain,q=>q.Instant==back.QuarterTime) : -1;
        _quarterIndex = Math.Max(quarter,0);
        if (_shortRain) { _rolling=true; _dayIndex=_timeline.Today; _selectedHour=_timeline.Current; }
        back.Comparison.CopyTo(_compare,0);
        _pinned = back.Pinned && (!_shortRain || quarter>=0); _hovered = -1; _listStart = back.ListScroll;
        // When a focused hourly column is rebuilt, its implicit bring-into-view
        // can race the saved dashboard position. Move focus outside of the row first.
        if (back.FromDashboard && back.Sender?.IsLoaded==true)
            Scroller.Focus(FocusState.Programmatic);
        RevealDate(); DrawHours(); ReadingFeedback();
        Scroller.UpdateLayout();
        var from = back.Sender;
        var entry = _hourPool[SelectedColumn].Button;
        if (from is Button b && _hourPool.Any(x=>ReferenceEquals(x.Button,b))) from=entry;
        var route=_navSequence;
        double scroll=Math.Min(back.Scroll,Scroller.ScrollableHeight);
        Scroller.ChangeView(null,scroll,null,true);
        if (from is not {IsLoaded:true,IsEnabled:true,Visibility:Visibility.Visible} || !from.Focus(FocusState.Keyboard))
            entry.Focus(FocusState.Keyboard);
        else DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,()=>{
            if(_closed || _forecastNavigation!=generation || _navSequence!=route || _navOpen ||
                from.FocusState==FocusState.Unfocused || Math.Abs(Scroller.VerticalOffset-scroll)<1)return;
            // Honor a resized layout when the caller has moved out of the old viewport.
            double top=from.TransformToVisual(Page).TransformPoint(new Windows.Foundation.Point()).Y;
            if(top+from.ActualHeight>scroll && top<scroll+Scroller.ViewportHeight)
                Scroller.ChangeView(null,scroll,null,true);
        });
        return true;
    }

    private void StartDemo(bool keyboard)
    {
        SetPreview("day");
        if(keyboard)SkyPicker.Focus(FocusState.Keyboard);
    }
    private void ExitDemo(bool keyboard)
    {
        SetPreview(null);
        if(!keyboard)return;
        if(_vm.Report==null)OfflineDemo.Focus(FocusState.Keyboard);
        else (DemoStart.Visibility==Visibility.Visible?DemoStart:MoreScene).Focus(FocusState.Keyboard);
    }
}
