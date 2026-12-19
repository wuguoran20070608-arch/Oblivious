using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Oblivious;
public sealed partial class MainWindow
{
    private int HourCount=>_vm.Report?.Hours.Length??0;
    private sealed record TimeBookmark(DateTime? Hour, int Column, int Mode, Control? Sender, double Scroll);
    private TimeBookmark? _returnToHour;
    private bool _routingToForecast;
    private void SetUpHourNavigation()
    {
        var wind=new KeyboardAccelerator{Key=VirtualKey.M,Modifiers=VirtualKeyModifiers.Control};
        wind.Invoked+=(_,e)=>e.Handled=GoToMorning();
        Root.KeyboardAccelerators.Add(wind);
        BackHour.Click+=(_,_)=>RestoreHour();
        Search.PreviewKeyDown+=(_,e)=>
        {
            if(e.Key==VirtualKey.Escape && DismissSearch())e.Handled=true;
        };
    }
    private bool DismissSearch()
    {
        if(!Search.IsSuggestionListOpen && _searchRequest is not {IsCancellationRequested:false})return false;
        _searchRequest?.Cancel();
        Search.IsSuggestionListOpen=false;
        return true;
    }
    private bool EscapeView()
    {
        if(DismissSearch())return true;
        if(_options.IsOpen || _places.IsOpen || _wardrobe.IsOpen || _dayPopup.IsOpen ||
            SceneMenu.IsOpen || SkyPicker.IsDropDownOpen)return false;
        if(RestoreHour())return true;
        if(_preview==null)return false;
        ExitDemo(true);
        return true;
    }
    private bool GoToMorning(Control? caller=null)
    {
        if(_closed || _vm.Report is not {} w || w.MorningIndex<0 || TimeCells.Children.Count<1)return false;
        _routingToForecast=true;
        caller??=FocusManager.GetFocusedElement(Root.XamlRoot) as Control;
        DismissSearch();
        _returnToHour??=new TimeBookmark(_selectedHour==0?null:w.Hours[_selectedHour].Time,
            _selectedHour-_offset,_mode,caller,Scroller.VerticalOffset);
        _mode=2;_selectedHour=w.MorningIndex;
        _offset=Math.Clamp(_selectedHour-Slots/2,0,HourCount-Slots);
        DrawTabs(true);DrawHours();ReadingFeedback();
        var tile=_hourPool[_selectedHour-_offset].Button;
        tile.Focus(FocusState.Keyboard);
        double y=HourlyCard.TransformToVisual(Scroller).TransformPoint(new Windows.Foundation.Point(0,0)).Y;
        if(y<0 || y+HourlyCard.ActualHeight>Scroller.ActualHeight)
            HourlyCard.StartBringIntoView(new BringIntoViewOptions{AnimationDesired=InteractiveMotion,VerticalAlignmentRatio=.45});
        // AutoSuggestBox can restore its internal TextBox one dispatch later while closing.
        // Finish this single navigation after the native suggestion popup has relinquished focus.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,()=>
        {
            _routingToForecast=false;
            if(_closed || _returnToHour==null || _mode!=2 || _selectedHour!=w.MorningIndex)return;
            DismissSearch();
            if(tile.FocusState!=FocusState.Keyboard)tile.Focus(FocusState.Keyboard);
        });
        return true;
    }
    private bool RestoreHour()
    {
        if(_returnToHour is not {} back || _vm.Report is not {} w)return false;
        _returnToHour=null;
        _selectedHour=back.Hour==null?0:Math.Max(0,Array.FindIndex(w.Hours,x=>x.Time==back.Hour));
        _offset=Math.Clamp(_selectedHour-back.Column,0,HourCount-Slots);
        _mode=back.Mode;
        DrawTabs(true);DrawHours();ReadingFeedback();
        var from=back.Sender;
        if(from is Button b && _hourPool.Any(x=>ReferenceEquals(x.Button,b)))from=_hourPool[_selectedHour-_offset].Button;
        if(from is not {IsLoaded:true,IsEnabled:true,Visibility:Visibility.Visible} || !from.Focus(FocusState.Keyboard))
            _hourPool[_selectedHour-_offset].Button.Focus(FocusState.Keyboard);
        Scroller.ChangeView(null,Math.Min(back.Scroll,Scroller.ScrollableHeight),null,true);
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
