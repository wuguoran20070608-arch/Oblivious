using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Oblivious.Core;
using Windows.System;
using static Oblivious.Core.WeatherService;
using static Oblivious.WeatherViewModel;
using Metric = Oblivious.Core.ForecastMetric;

namespace Oblivious;

public sealed partial class MainWindow
{
    private sealed class HourTile
    {
        internal readonly Button Button = ForecastButton();
        internal readonly Grid Panel = new() { CornerRadius = new CornerRadius(11) };
        internal int Index;
    }
    private readonly List<HourTile> _hourPool = [];
    private int _cardsInView;
    private double _cardStep;
    private int _listRevision;
    private bool ExtraListField => _metric == Metric.Precipitation || (!_expandedList &&
        _metric is Metric.Clouds or Metric.Humidity or Metric.Visibility or Metric.Pressure or Metric.Ultraviolet);
    private double ListHeight => Math.Ceiling(((_expandedList ? 466 : 268) + (ExtraListField ? 27 : 0))*TextScale + 12);
    private static string WindSource(Hour h) => !double.IsFinite(h.WindSpeed) ? "—" : h.WindSpeed < .5 ? "静风" :
        double.IsFinite(h.WindFrom) ? Direction((int)h.WindFrom) : "—";
    private string ListMetric(Hour h) => (_metric == Metric.Precipitation ? "水量" : Metrics[(int)_metric]) + " " +
        ValueLabel(ForecastTimeline.Value(h,_metric),_metric);
    private bool HourFocused => _hourPool.Any(t => t.Button.FocusState == FocusState.Keyboard);

    private void PrepareColumns(double width, double left, double right)
    {
        TimeCells.Margin = new Thickness(left,0,right,0);
        int n = Slots;
        while (TimeCells.Children.Count > n) TimeCells.Children.RemoveAt(TimeCells.Children.Count-1);
        while (TimeCells.ColumnDefinitions.Count > n) TimeCells.ColumnDefinitions.RemoveAt(TimeCells.ColumnDefinitions.Count-1);
        while (TimeCells.ColumnDefinitions.Count < n) TimeCells.ColumnDefinitions.Add(new ColumnDefinition());
        for (int i=0;i<n;i++)
        {
            if (_hourPool.Count <= i)
            {
                var tile = new HourTile();
                tile.Button.Content = tile.Panel;
                tile.Button.Click += (_,_) =>
                {
                    if (_shortRain) SelectQuarter(tile.Index, false);
                    else SelectHour(tile.Index, false);
                };
                tile.Button.KeyDown += (_,e) => e.Handled = HandleHourKey(e.Key,tile.Index);
                tile.Button.GotFocus += (_,_) =>
                {
                    // A queued focus event can outlive a refresh or a switch from 15-minute
                    // cells to hours. Never let the previous column overwrite the selected time.
                    if (!_painting && tile.Button.FocusState == FocusState.Keyboard && _vm.Report != null &&
                        tile.Button.IsTabStop && ReferenceEquals(FocusManager.GetFocusedElement(Root.XamlRoot),tile.Button))
                    {
                        _pinned = true; _hovered = -1;
                        UpdateReading();
                    }
                };
                tile.Button.LostFocus += (_,_) => { if (!_painting && !_list) ShowCursor(); };
                tile.Button.PointerEntered += (_,e) =>
                {
                    if (_list || e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Touch) return;
                    HoverHour(tile);
                };
                tile.Button.PointerExited += (_,_) =>
                {
                    if (_hovered == (_shortRain ? tile.Index : tile.Index-_offset)) { _hovered = -1; ShowCursor(); }
                };
                _hourPool.Add(tile);
            }
            var current = _hourPool[i];
            if (current.Button.Parent == null) At(TimeCells,current.Button,i);
            current.Index = _shortRain ? i : _offset+i;
            current.Button.Margin = _list ? new Thickness(5,0,5,10) : new Thickness(0);
            current.Button.CornerRadius = new CornerRadius(_list ? 13 : 4);
            // The chart has its own keyboard focus outline under the readout.
            current.Button.UseSystemFocusVisuals = _list;
            if (!_list) ToolTipService.SetToolTip(current.Button,null);
            current.Button.Foreground = Fg;
            current.Button.Background = _list ? TileFill : Ink(0,0);
            current.Panel.Children.Clear();
            current.Panel.Padding = new Thickness(0);
            TimeCells.ColumnDefinitions[i].Width = _list ? new GridLength(_cardStep) : new GridLength(1,GridUnitType.Star);
            AutomationProperties.SetName(current.Button, Reading(i));
            AutomationProperties.SetPositionInSet(current.Button,i+1);
            AutomationProperties.SetSizeOfSet(current.Button,n);
        }
        TimeCells.Width = _list ? Math.Ceiling(_cardStep*n) : double.NaN;
    }

    private void HoverHour(HourTile item)
    {
        int pos=_shortRain ? item.Index : item.Index-_offset;
        if (pos<0 || pos>=Slots || _hovered==pos) return;
        _hovered=pos;
        ShowCursor();
    }

    private string LocalHour(int index)
    {
        var h = _timeline.Samples[index];
        bool cached = _vm.Report!.IsCached;
        string date = cached ? h.Time.ToString("M/d") : (h.Time.Date-_vm.Report.Time.Date).Days switch
        {
            -1 => "昨天", 0 => "今天", 1 => "明天", 2 => "后天", _ => h.Time.ToString("M/d")
        };
        bool repeated = index > 0 && _timeline.Samples[index-1].Time == h.Time;
        return $"{date} {h.Time:HH:mm}" + (repeated ? "（第二次）" : "");
    }

    private string Reading(int pos)
    {
        if (_shortRain)
        {
            var q = _timeline.ShortRain[pos];
            return $"{q.Time:M月d日 HH:mm} 前 15 分钟降水 {Formatted(q.Amount," mm","0.##")}，强度 {Formatted(q.Rate," mm/h","0.##")}";
        }
        int index = _offset + pos;
        var h = _timeline.Samples[index];
        string first = $"{LocalHour(index)}  {Describe(h.Code)}  气温 {Degrees(h.Temperature)}{_vm.Unit[^1]}";
        string common = $"降水概率 {ChanceText(h.RainChance)}  风速 {Formatted(h.WindSpeed," km/h")}";
        if (_list)
            return first + $"  体感 {Degrees(h.Apparent)}  " + common + $"  风向 {WindSource(h)}" +
                (ExtraListField ? "  "+ListMetric(h) : "") + (!_expandedList ? "" :
                $"  云量 {Formatted(h.Cloud,"%")}  可见度 {Formatted(h.VisibilityKm," km")}  阵风 {Formatted(h.Gust," km/h")}  湿度 {Formatted(h.Humidity,"%")}  露点 {Degrees(h.DewPoint)}  气压 {Formatted(h.Pressure," hPa")}  紫外线 {Formatted(h.Uv)}");
        string detail = _metric switch
        {
            Metric.Precipitation => $"前一小时降水 {Formatted(h.Precipitation," mm","0.##")}",
            Metric.Wind => $"来向 {WindSource(h)}  阵风 {Formatted(h.Gust," km/h")}",
            Metric.Humidity => $"相对湿度 {Formatted(h.Humidity,"%")}  露点 {Degrees(h.DewPoint)}",
            Metric.Overview or Metric.Apparent => $"体感温度 {Degrees(h.Apparent)}",
            Metric.Ultraviolet => $"紫外线 {Formatted(h.Uv)}  {ForecastTimeline.UvGrade(h.Uv)}",
            _ => Metrics[(int)_metric]+" "+ValueLabel(ForecastTimeline.Value(h,_metric),_metric)
        };
        return $"{first}  {detail}  {common}";
    }

    private void UpdateReading()
    {
        if (_vm.Report == null || _hourPool.Count < Slots || SelectedColumn < 0 || SelectedColumn >= Slots) return;
        for (int i = 0; i < Slots; i++)
        {
            bool active = i == SelectedColumn;
            var tile = _hourPool[i];
            tile.Button.IsTabStop = active;
            AutomationProperties.SetItemStatus(tile.Button, active ? "已选时段" : "");
            tile.Panel.BorderBrush = Contrast ? NormalInk : active ? Accent : Rule;
            tile.Panel.BorderThickness = new Thickness(Contrast && active ? 2 : _list ? 1 : 0);
            tile.Panel.Background = active && _list ? SelectedFill : null;
        }
        string report = Reading(SelectedColumn);
        if (FocusReading.Text != report)
        {
            FocusReading.Text = report;
            AutomationProperties.SetName(FocusReading, report);
            if (HourFocused) FrameworkElementAutomationPeer.FromElement(FocusReading)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        Recenter.Visibility = Show(!_rolling || _selectedHour != _timeline.Current || _shortRain);
        ShowCursor();
    }

    private void SelectQuarter(int index,bool focus)
    {
        _quarterIndex = Math.Clamp(index,0,Slots-1);
        _pinned = true; _hovered = -1; UpdateReading();
        if (focus) _hourPool[SelectedColumn].Button.Focus(FocusState.Keyboard);
    }

    private void SelectHour(int index,bool focus)
    {
        if (_vm.Report == null || _closed) return;
        int old = _selectedHour;
        _selectedHour = Math.Clamp(index,0,HourCount-1);
        _pinned = true; _hovered = -1;
        if (_shortRain || !Range.Contains(_selectedHour))
        {
            _rolling = _shortRain = false;
            _dayIndex = _timeline.DateOf(_selectedHour);
            _listStart = -1;
            RevealDate(); DrawHours();
        }
        else UpdateReading();
        if (focus)
        {
            var item = _hourPool[SelectedColumn].Button;
            item.Focus(FocusState.Keyboard);
            if (_list) item.StartBringIntoView(new BringIntoViewOptions {AnimationDesired=InteractiveMotion});
        }
        if (_selectedHour != old) ReadingFeedback();
    }

    private bool HandleHourKey(VirtualKey key,int index)
    {
        if (key is VirtualKey.PageUp or VirtualKey.PageDown)
        {
            ChangePeriod(key == VirtualKey.PageUp ? -1 : 1, true);
            return true;
        }
        int goal = key switch
        {
            VirtualKey.Left => index - 1, VirtualKey.Right => index + 1,
            VirtualKey.Home => 0, VirtualKey.End => _shortRain ? Slots-1 : HourCount-1,
            VirtualKey.Enter or VirtualKey.Space => index, _ => int.MinValue
        };
        if (goal == int.MinValue) return false;
        if (_shortRain) SelectQuarter(goal,true); else SelectHour(goal,true);
        return true;
    }

    private void ChangePeriod(int direction, bool focus = false)
    {
        if (_vm.Report == null || _shortRain) return;
        if (_list && _cardStep > 0)
        {
            double offset = HourScroller.HorizontalOffset;
            double max = HourScroller.ScrollableWidth;
            if (direction > 0 ? offset < max-1 : offset > 1)
            {
                double goal = Math.Clamp(offset + direction*_cardsInView*_cardStep,0,max);
                int target = _offset + (int)Math.Round(goal/_cardStep);
                SelectHour(target,focus);
                HourScroller.ChangeView(goal, null, null, !InteractiveMotion);
                return;
            }
        }
        int day = _dayIndex + direction;
        if (day < 0 || day >= _timeline.Dates.Length) return;
        int hour = _timeline.SameHourOn(_selectedHour,day);
        _dayIndex = day; _rolling = false; _hovered = -1; _pinned = focus;
        _selectedHour = focus ? hour : direction > 0 || !_list ? Range.First : Range.Limit-1;
        _listStart = -1;
        RevealDate(); DrawHours(); ForecastFeedback();
        if (focus) _hourPool[SelectedColumn].Button.Focus(FocusState.Keyboard);
    }

    private void UpdateArrows()
    {
        if (_timeline == null) return;
        Prev.IsEnabled = !_shortRain && (_dayIndex > 0 || _list && HourScroller.HorizontalOffset > 1);
        Next.IsEnabled = !_shortRain && (_dayIndex < _timeline.Dates.Length-1 || _list && HourScroller.HorizontalOffset < HourScroller.ScrollableWidth-1);
        Prev.Visibility = Show(Prev.IsEnabled);
        Next.Visibility = Show(Next.IsEnabled);
        Prev.Margin = new Thickness(_list ? -17 : _chartLeft-13,0,0,0);
        Next.Margin = new Thickness(0,0,_list ? -17 : _chartRight>1 ? _chartRight-10 : -7,0);
    }

    private void DrawList(double width)
    {
        double previous = _cardStep;
        _cardsInView = Math.Clamp((int)((width + 4)/(149*TextScale)),1,Slots);
        _cardStep = width/_cardsInView;
        if (previous>0 && _listStart<0 && HourScroller.HorizontalOffset>0 && Math.Abs(previous-_cardStep)>.001)
            _listStart=HourScroller.HorizontalOffset/previous*_cardStep;
        PrepareColumns(width,0,0);
        for (int i=0;i<Slots;i++)
        {
            var tile = _hourPool[i];
            var h = _timeline.Samples[tile.Index];
            var body = new StackPanel { Spacing=3*TextScale, Margin=new Thickness(11,13*TextScale,9,8) };
            bool now = tile.Index == _timeline.Current && !_vm.Report!.IsCached;
            string date = i == 0 || h.Time.Date != _timeline.Samples[tile.Index-1].Time.Date ? h.Time.ToString("M/d  ") : "";
            bool repeat = tile.Index>0 && h.Time==_timeline.Samples[tile.Index-1].Time;
            string time = now ? "当前" : date + h.Time.ToString("HH:mm") + (repeat ? " ②" : "");
            body.Children.Add(ForecastText(time,14,true));
            var icon = ForecastIcon(h.Code,h.IsDay,37*TextScale);
            icon.Margin = new Thickness(0,8*TextScale,0,2*TextScale);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            body.Children.Add(icon);
            body.Children.Add(ForecastText(Degrees(h.Temperature),19,true));
            var description = ForecastText(Describe(h.Code),14,false,true);
            description.Margin = new Thickness(0,0,0,9*TextScale);
            body.Children.Add(description);
            void Field(string title, string value, bool active=false)
            {
                var line = new Grid { ColumnSpacing=4, Height=24*TextScale };
                Columns(line,-1,-2.35);
                var tag = ForecastText(title,12,false,true);
                var reading = ForecastText(value,13,active);
                if (active) reading.Foreground=Accent;
                reading.HorizontalAlignment=HorizontalAlignment.Right;
                At(line,tag,0);
                At(line,new Viewbox {Child=reading,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
                    HorizontalAlignment=HorizontalAlignment.Right},1);
                body.Children.Add(line);
            }
            Field("体感",Degrees(h.Apparent),_metric==Metric.Apparent);
            Field("降水",ChanceText(h.RainChance),_metric==Metric.Precipitation);
            Field("风速",Formatted(h.WindSpeed," km/h"),_metric==Metric.Wind);
            Field("风向",WindSource(h));
            if (ExtraListField)
                Field(_metric switch {Metric.Precipitation=>"水量", Metric.Visibility=>"可见", Metric.Ultraviolet=>"紫外", _=>Metrics[(int)_metric]},
                    ValueLabel(ForecastTimeline.Value(h,_metric),_metric),true);
            if (_expandedList)
            {
                Field("云量",Formatted(h.Cloud,"%","0"),_metric==Metric.Clouds);
                Field("可见",Formatted(h.VisibilityKm," km"),_metric==Metric.Visibility);
                Field("阵风",Formatted(h.Gust," km/h"));
                Field("湿度",Formatted(h.Humidity,"%","0"),_metric==Metric.Humidity);
                Field("露点",Degrees(h.DewPoint));
                Field("气压",Formatted(h.Pressure," hPa","0"),_metric==Metric.Pressure);
                Field("紫外",Formatted(h.Uv),_metric==Metric.Ultraviolet);
            }
            tile.Panel.Children.Add(body);
            ToolTipService.SetToolTip(tile.Button,Reading(i));
        }
        int revision = ++_listRevision;
        double offset = _listStart >= 0 ? _listStart : Math.Max(0, SelectedColumn*_cardStep);
        _listStart = -1;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,()=>
        {
            if (_closed || !_list || revision != _listRevision) return;
            HourScroller.ChangeView(Math.Min(offset,HourScroller.ScrollableWidth),null,null,true);
            UpdateArrows();
        });
    }
}
