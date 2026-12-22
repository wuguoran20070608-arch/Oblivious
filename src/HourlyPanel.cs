using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using Windows.System;
using Windows.UI.ViewManagement;
using static Oblivious.WeatherViewModel;
using Metric = Oblivious.Core.ForecastMetric;

namespace Oblivious;

public sealed partial class MainWindow
{
    private static readonly string[] Metrics = ["概览","降水","风速","湿度","云量","气压","紫外线","可见度","体感温度"];
    private static readonly string[] CompareLabels = ["体感温度","累计降水","阵风","露点","","","","","温度"];
    private readonly bool[] _compare = [false,true,true,true,false,false,false,false,true];
    private readonly Dictionary<string,BitmapImage> _forecastIcons = new();
    private ForecastTimeline _timeline = null!;
    private Metric _metric;
    private int _selectedHour, _dayIndex, _firstDate, _quarterIndex;
    private bool _rolling = true, _list, _expandedList, _shortRain, _syncToolbar, _redrawPending;
    private bool _pinned, _painting;
    private int _hovered = -1;
    private double _listStart = -1;
    private ForecastRange Range => _rolling ? _timeline.Rolling : _timeline.Dates[_dayIndex].Range;
    private int _offset => Range.First;
    private int Slots => _shortRain ? _timeline.ShortRain.Length : Range.Count;
    private int HourCount => _timeline.Samples.Length;
    private int SelectedColumn => _shortRain ? _quarterIndex : _selectedHour - _offset;
    private bool Comparing => _compare[(int)_metric];
    private double PanelWidth => Math.Max(1, ForecastBody.ActualWidth);
    private bool SlimPanel => PanelWidth < 810 * TextScale;
    private SolidColorBrush Fg => Contrast ? NormalInk : Dark ? Ink(0xFAFAFF) : Ink(0x172747);
    private SolidColorBrush Quiet => Contrast ? NormalInk : Dark ? Ink(0xC2C8DF) : Ink(0x4B5D78);
    private SolidColorBrush Rule => Contrast ? NormalInk : Dark ? Ink(0xD3E1FF,38) : Ink(0x415E8D,38);
    private SolidColorBrush ActivePill => Contrast ? new(_ui.UIElementColor(UIElementType.Highlight)) : Ink(0xFFD44D);
    private SolidColorBrush PillText => Contrast ? new(_ui.UIElementColor(UIElementType.HighlightText)) : Ink(0x30304B);
    private SolidColorBrush TileFill => Contrast ? NormalBackground : Dark ? Ink(0xFFFFFF,14) : Ink(0xFFFFFF,145);
    private static string ChanceText(int chance) => chance < 0 ? "—" : $"{chance}%";
    private static string Formatted(double number, string unit="", string format="0.#") =>
        double.IsFinite(number) ? number.ToString(format) + unit : "—";
    private string Degrees(double temperature) => double.IsFinite(temperature) ? _vm.Degree(temperature) : "—";
    private double DegreesValue(double temperature) => _vm.Prefs.Fahrenheit ? temperature * 1.8 + 32 : temperature;
    private string ValueLabel(double value, Metric metric) => metric switch
    {
        Metric.Overview or Metric.Apparent => Degrees(value),
        Metric.Humidity or Metric.Clouds => Formatted(value, "%","0"),
        Metric.Pressure => Formatted(value," hPa","0"),
        Metric.Visibility => Formatted(value," km"),
        Metric.Wind => Formatted(value," km/h"),
        Metric.Precipitation => Formatted(value," mm","0.##"),
        _ => Formatted(value)
    };

    private TextBlock ForecastText(string value, double size = 14, bool bold = false, bool muted = false)
    {
        var text = Text(value, size * TextScale, bold);
        text.IsTextScaleFactorEnabled = false; // use the same measured scale for text and slot geometry
        text.Foreground = muted ? Quiet : Fg;
        if (bold) text.FontWeight=FontWeights.Bold;
        return text;
    }

    private BitmapImage ForecastBitmap(string name)
    {
        if (!_forecastIcons.TryGetValue(name, out var bitmap))
            _forecastIcons.Add(name, bitmap = Picture("Weather/" + name));
        return bitmap;
    }

    private Image LocalWeatherIcon(int code, bool day, double size)
    {
        return new Image { Source = code < 0 ? null : ForecastBitmap(Icon(code, day)), Width = size, Height = size,
            VerticalAlignment = VerticalAlignment.Center, Stretch = Stretch.Uniform };
    }

    private static Button ForecastButton() => new()
    {
        Style = (Style)Application.Current.Resources["ForecastCell"],
        Padding = new Thickness(0), CornerRadius = new CornerRadius(12)
    };

    private void SetupForecast()
    {
        for (int i = 0; i < Metrics.Length; i++)
        {
            int id = i;
            var tab = ForecastButton();
            tab.CornerRadius = new CornerRadius(32);
            tab.Content = Text(Metrics[i],14,false,HorizontalAlignment.Center);
            tab.Click += (_,_) => SelectMetric(id,true);
            tab.KeyDown += (_,e) =>
            {
                int next = e.Key switch
                {
                    VirtualKey.Left => (id + Metrics.Length - 1) % Metrics.Length,
                    VirtualKey.Right => (id + 1) % Metrics.Length,
                    VirtualKey.Home => 0, VirtualKey.End => Metrics.Length - 1, _ => -1
                };
                if (next < 0) return;
                e.Handled = true;
                SelectMetric(next,true);
                ((Button)Tabs.Children[next]).Focus(FocusState.Keyboard);
            };
            Tabs.Children.Add(tab);
            var item = new RadioMenuFlyoutItem { Text = Metrics[i], GroupName = "hourly" };
            item.Click += (_,_) => SelectMetric(id,true);
            MetricMenu.Items.Add(item);
        }
        ViewSelector.SelectedItem = GraphItem;
        ViewSelector.SelectionChanged += (_,_) =>
        {
            if (!_syncToolbar && ViewSelector.SelectedItem != null) SetHourView(ViewSelector.SelectedItem == ListItem,true);
        };
        ExpandHours.Click += (_,_) =>
        {
            _expandedList = !_expandedList;
            _listStart = HourScroller.HorizontalOffset;
            DrawHours(); ForecastFeedback();
        };
        CompareSwitch.Toggled += (_,_) =>
        {
            if (_syncToolbar) return;
            _compare[(int)_metric] = CompareSwitch.IsOn;
            DrawHours(); ForecastFeedback();
        };
        DatesPrev.Click += (_,_) => SlideDates(-1);
        DatesNext.Click += (_,_) => SlideDates(1);
        DateLane.PointerWheelChanged += (_,e) =>
        {
            var p = e.GetCurrentPoint(DateLane).Properties;
            if (!p.IsHorizontalMouseWheel && !e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift)) return;
            SlideDates(Math.Sign(p.MouseWheelDelta) * (p.IsHorizontalMouseWheel ? 1 : -1));
            e.Handled = true;
        };
        DateCards.ManipulationMode = ManipulationModes.TranslateX;
        DateCards.ManipulationCompleted += (_, e) =>
        {
            if (Math.Abs(e.Cumulative.Translation.X) > 32) SlideDates(-Math.Sign(e.Cumulative.Translation.X));
        };
        RainFour.Click += (_,_) => SetRainRange(true);
        RainFull.Click += (_,_) => SetRainRange(false);
        Recenter.Click += (_,_) => ToCurrent();
        HourlyCard.SizeChanged += (_,e) => { if (e.NewSize.Width!=e.PreviousSize.Width) QueueForecast(); };
        ForecastBody.SizeChanged += (_,e) => { DrawSurface(); if (e.NewSize.Width!=e.PreviousSize.Width) QueueForecast(); };
        HourPlot.SizeChanged += (_,_) => SyncPrecipitationMotion();
        HourPlot.PointerExited += (_,_) => { if (_hovered != -1) { _hovered = -1; ShowCursor(); } };
        HourScroller.ViewChanged += (_,_) => { if (_list) UpdateArrows(); };
        HourScroller.SizeChanged += (_,_) => { if (_list) UpdateArrows(); };
        Scroller.ViewChanged += (_,_) => SyncPrecipitationMotion();
        HourPlot.Loaded += (_,_) => { QueueForecast(); SyncPrecipitationMotion(); };
    }

    // Keep the page still on background refresh. Explicit navigation reveals the whole plot if it fits.
    private int _forecastNavigation;
    private void RevealForecastPanel(bool start = false)
    {
        int id=++_forecastNavigation;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (id!=_forecastNavigation || _closed || !HourlyCard.IsLoaded || Forecast.Visibility != Visibility.Visible || _vm.Report==null) return;
            Scroller.UpdateLayout();
            double y=HourlyCard.TransformToVisual(Scroller).TransformPoint(new Windows.Foundation.Point()).Y;
            double visible=Scroller.ViewportHeight;
            double height=HourlyCard.ActualHeight;
            if (visible<=0 || height<=0 || (!start && y>=0 && y+height<=visible)) return;
            if (!start && height>visible && y<=1) return;
            double target=Scroller.VerticalOffset+y-Math.Max(0,Math.Min(12,(visible-height)/2));
            Scroller.ChangeView(null,Math.Clamp(target,0,Scroller.ScrollableHeight),null,start || !InteractiveMotion);
        });
    }

    private void LoadTimeline(Weather weather, bool changed)
    {
        long? key = !changed && _timeline != null && (_pinned || !_rolling || _list || _selectedHour != _timeline.Current)
            ? _timeline.Samples[_selectedHour].Instant : null;
        long? quarter = !changed && _shortRain && _timeline != null && _pinned ? _timeline.ShortRain[_quarterIndex].Instant : null;
        if (_list && !changed) _listStart = HourScroller.HorizontalOffset;
        _timeline = ForecastTimeline.From(weather);
        int match = key.HasValue ? _timeline.Find(key.Value) : -1;
        if (match < 0)
        {
            _rolling = true; _dayIndex = _timeline.Today; _selectedHour = _timeline.Current;
            _pinned = false;
        }
        else
        {
            _selectedHour = match;
            _rolling &= _timeline.Rolling.Contains(match);
            _dayIndex = _rolling ? _timeline.Today : _timeline.DateOf(match);
        }
        if (changed)
        {
            _firstDate = Math.Max(0, _dayIndex-1);
            _listStart = -1;
            _shortRain = false;
        }
        _shortRain &= _timeline.ShortRain.Length == 16 && !weather.IsCached;
        if (_shortRain)
        {
            int q = quarter.HasValue ? Array.FindIndex(_timeline.ShortRain,s=>s.Instant==quarter.Value) : -1;
            _dayIndex = _timeline.Today; _rolling = true; _selectedHour = _timeline.Current;
            _quarterIndex = Math.Max(0,q); _pinned = q>=0;
        }
        _hovered = -1;
        RevealDate();
    }

    private void QueueForecast()
    {
        if (_closed || _redrawPending) return;
        _redrawPending = true;
        DispatcherQueue.TryEnqueue(() =>
        {
            _redrawPending = false;
            if (_closed) return;
            DrawHours();
        });
    }

    private (double Width, double Scale, bool Tight, bool Dark, bool Contrast, bool List, Metric Metric)? _tabLayout;
    private void DrawTabs()
    {
        if (_closed || Tabs.Children.Count == 0) return;
        double width = PanelWidth, scale = TextScale;
        var state = (width, scale, Root.ActualWidth < 660, Dark, Contrast, _list, _metric);
        if (_tabLayout == state) return;
        _tabLayout = state;
        double pad = Root.ActualWidth < 660 ? 10 : 14;
        HourlyCard.Padding = new Thickness(pad, 12, pad, 12);
        HourlyCard.Background = Contrast ? NormalBackground :
            Dark ? Gradient(Tint(0x302F54), Tint(0x1C2242), true) :
                   Gradient(Tint(0xE0EAF8), Tint(0xD7E4F5), true);
        HourlyCard.BorderThickness = new Thickness(Contrast ? 1 : 0);
        HourlyCard.BorderBrush = Rule;
        HoursTitle.Foreground = Fg;
        HoursTitle.FontWeight = PlotTitle.FontWeight = FontWeights.Bold;
        double desired = 0;
        for (int i = 0; i < Metrics.Length; i++)
        {
            var b = (Button)Tabs.Children[i];
            var label = (TextBlock)b.Content;
            bool active = i == (int)_metric;
            double buttonWidth = Math.Ceiling((Metrics[i].Length * 14 + 24) * scale);
            desired += buttonWidth + (i == 0 ? 0 : Tabs.Spacing);
            b.Width = buttonWidth; b.Height = Math.Ceiling(40 + 24 * (scale-1));
            b.IsTabStop = active;
            b.Background = active ? ActivePill : TileFill;
            label.Foreground = b.Foreground = active ? PillText : Quiet;
            label.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
            ((RadioMenuFlyoutItem)MetricMenu.Items[i]).IsChecked = active;
            AutomationProperties.SetName(b, Metrics[i]);
            AutomationProperties.SetItemStatus(b, active ? "已选择" : "未选择");
        }
        bool narrow = width < desired + 242 * scale + 32;
        bool split = width < 265 * scale + 42;
        HourlyHeader.RowSpacing = split ? 8 : 0;
        // Transfer focus before collapsing the old control. Otherwise WinUI
        // advances to the chart/list selector and the chosen metric is lost.
        if (narrow)
        {
            MetricPicker.Visibility = Visibility.Visible;
            if (Tabs.Children.OfType<Button>().Any(b => b.FocusState == FocusState.Keyboard))
                MetricPicker.Focus(FocusState.Keyboard);
            Tabs.Visibility = Visibility.Collapsed;
        }
        else
        {
            Tabs.Visibility = Visibility.Visible;
            if (MetricPicker.FocusState == FocusState.Keyboard)
                ((Button)Tabs.Children[(int)_metric]).Focus(FocusState.Keyboard);
            MetricPicker.Visibility = Visibility.Collapsed;
        }
        MetricPicker.Content = Metrics[(int)_metric];
        MetricPicker.Background = ActivePill; MetricPicker.Foreground = PillText;
        MetricPicker.FontWeight = FontWeights.SemiBold;
        MetricPicker.MinHeight = 34;
        AutomationProperties.SetName(MetricPicker, "预报指标，" + Metrics[(int)_metric]);
        Grid.SetRow(TabArea, split ? 1 : 0);
        Grid.SetColumn(TabArea, split ? 0 : 1);
        Grid.SetColumnSpan(TabArea, split ? 3 : 1);
        ViewTrack.Background = Contrast ? NormalBackground : Dark ? Ink(0x191C38,90) : Ink(0x6B86B7,25);
        ViewTrack.BorderBrush = Rule;
        GraphItem.Text = narrow ? "" : "图表"; ListItem.Text = narrow ? "" : "列表";
        foreach (var item in new[]{GraphItem, ListItem})
        {
            bool active = (item == ListItem) == _list;
            item.Width = narrow ? 42 : Math.Ceiling(71 * scale);
            item.Height = narrow ? 34 : 38 + (scale-1)*18;
            item.Background = active ? (Contrast ? ActivePill : Dark ? Ink(0xFFFFFF,26) : Ink(0xFFFFFF,236)) : Ink(0,0);
            item.BorderBrush = active ? Rule : Ink(0,0);
            item.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
            item.Foreground = active ? (Contrast ? PillText : Fg) : Quiet;
        }
        foreach (var a in new[]{DatesNext, DatesPrev, Prev, Next})
        {
            a.Background = Contrast ? NormalBackground : Dark ? Ink(0x22232B,239) : Ink(0xFFFFFF,247);
            a.Foreground = Fg; a.BorderBrush = Rule;
        }
        double gutter = SlimPanel ? (PanelWidth < 590 ? 10 : 15) : (PanelWidth >= 1220 ? 15 : 17);
        HourPanel.Padding = new Thickness(gutter, SlimPanel ? 5 : 8, gutter, SlimPanel ? 8 : 14);
        HourlyCard.RowSpacing = SlimPanel ? 12 : 16;
        HourPanel.RowSpacing = SlimPanel ? 6 : 8;
    }

    private void SelectMetric(int index,bool reveal=false)
    {
        if (_closed || index < 0 || index >= Metrics.Length || (int)_metric == index) return;
        if (_list) _listStart = HourScroller.HorizontalOffset;
        LeaveQuarters();
        _metric = (Metric)index;
        _hovered = -1;
        DrawHours();
        ForecastFeedback();
        if (reveal) RevealForecastPanel();
    }

    private void LeaveQuarters()
    {
        if (!_shortRain) return;
        if (_pinned)
        {
            // A precipitation quarter belongs to the hour ending at or immediately after it.
            long tick=_timeline.ShortRain[_quarterIndex].Instant;
            int enclosing=Array.FindIndex(_timeline.Samples,h=>h.Instant>=tick);
            if (_timeline.Rolling.Contains(enclosing)) _selectedHour=enclosing;
        }
        _shortRain=false;
    }

    private void SetHourView(bool list,bool reveal=false)
    {
        if (_list == list) return;
        LeaveQuarters();
        _list = list; _hovered = -1;
        _listStart = -1;
        DrawHours();
        ForecastFeedback();
        if (reveal) RevealForecastPanel();
    }

    private void SetRainRange(bool brief)
    {
        if (_metric != Metric.Precipitation || _list || _timeline == null) return;
        if (brief && (_vm.Report!.IsCached || _timeline.ShortRain.Length != 16)) return;
        if (brief) { _rolling = true; _dayIndex = _timeline.Today; _selectedHour = _timeline.Current; RevealDate(); }
        if (!brief) LeaveQuarters();
        _shortRain = brief; _pinned = false; _quarterIndex = 0; _hovered = -1;
        DrawHours(); ForecastFeedback();
    }

    private void ConfigureActions()
    {
        bool rain = _metric == Metric.Precipitation && !_list;
        bool showCompare = !_list && CompareLabels[(int)_metric].Length != 0;
        bool cached = _vm.Report!.IsCached;
        _syncToolbar = true;
        try
        {
            var choice = _list ? ListItem : GraphItem;
            if (ViewSelector.SelectedItem != choice) ViewSelector.SelectedItem = choice;
            string extra = CompareLabels[(int)_metric];
            CompareSwitch.Visibility = Show(showCompare);
            CompareSwitch.IsOn = Comparing;
            CompareSwitch.OnContent = CompareSwitch.OffContent = extra;
            CompareSwitch.Foreground = Quiet;
            AutomationProperties.SetName(CompareSwitch, "显示" + extra);
            RainPeriods.Visibility = Show(rain);
            RainFour.IsEnabled = !cached && _timeline.ShortRain.Length == 16;
            ToolTipService.SetToolTip(RainFour, RainFour.IsEnabled ? "从预报时刻起的四小时降水" : "没有可用的 15 分钟数据");
            RainFull.Content = Range.Count == 24 ? "24 小时" : $"{Range.Count} 小时";
            RainFour.Background = _shortRain ? SelectedFill : Ink(0,0);
            RainFull.Background = _shortRain ? Ink(0,0) : SelectedFill;
            RainFour.Foreground = _shortRain ? Accent : Quiet;
            RainFull.Foreground = _shortRain ? Quiet : Accent;
            AutomationProperties.SetItemStatus(RainFour, _shortRain ? "已选择" : "");
            AutomationProperties.SetItemStatus(RainFull, !_shortRain ? "已选择" : "");
            ExpandHours.Visibility = Show(_list);
            ExpandHours.Content = _expandedList ? "收起" : "展开";
            ExpandHours.Foreground = Accent;
            AutomationProperties.SetName(ExpandHours, _expandedList ? "收起小时详情" : "展开小时详情");
            PlotTitle.Text = Metrics[(int)_metric];
            PlotTitle.Foreground = Fg;
            BackHour.Visibility = Show(_returnToHour != null);
            Recenter.Visibility = Show(!_rolling || _selectedHour != _timeline.Current || _shortRain);
            RecenterText.Text = cached ? "预报起点" : "回到当前";
            RecenterText.Visibility = Show(PanelWidth/TextScale > (rain ? 600 : 450));
            Recenter.Foreground = Accent;
            ToolTipService.SetToolTip(Recenter, RecenterText.Text);
            bool wrap = PanelWidth/TextScale < (rain ? 540 : 336);
            PlotHeader.RowSpacing = wrap ? 4 : 0;
            CompareSwitch.Margin = new Thickness(0,-4,0,-4);
            Grid.SetRow(ChartActions, wrap ? 1 : 0);
            Grid.SetColumn(ChartActions, wrap ? 0 : 2);
            Grid.SetColumnSpan(ChartActions, wrap ? 3 : 1);
            ChartActions.Orientation = rain && PanelWidth/TextScale < 322 ? Orientation.Vertical : Orientation.Horizontal;
            ChartActions.HorizontalAlignment = wrap ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        }
        finally { _syncToolbar = false; }
    }

    private void DrawHours()
    {
        if (_painting || _closed || _vm.Report == null || _timeline == null || PanelWidth < 100) return;
        bool restoreKeyboard = HourFocused;
        _painting = true;
        try
        {
            DrawTabs();
            DrawDates();
            ConfigureActions();
            double width = PanelWidth - HourPanel.Padding.Left - HourPanel.Padding.Right;
            double height = _list ? ListHeight : (SlimPanel ? 281 : PanelWidth >= 1220 ? 394 : 349) + 134 * (TextScale-1);
            HourPlot.Height = Math.Ceiling(height);
            PlotFrame.BorderBrush = Rule;
            PlotFrame.Visibility = Show(!_list);
            HourScroller.HorizontalScrollMode = _list ? ScrollMode.Enabled : ScrollMode.Disabled;
            HourScroller.HorizontalScrollBarVisibility = _list ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            StopDrops(); _drops = null;
            Curve.Children.Clear();
            HourDetail.Children.Clear();
            if (_list) DrawList(width);
            else DrawGraph(width, HourPlot.Height);
            if (restoreKeyboard && _hourPool[SelectedColumn].Button.FocusState!=FocusState.Keyboard)
            {
                _hourPool[SelectedColumn].Button.IsTabStop=true;
                _hourPool[SelectedColumn].Button.Focus(FocusState.Keyboard);
            }
            UpdateReading();
            UpdateArrows();
            DrawFooter(width);
            DrawSurface();
            SyncPrecipitationMotion();
        }
        finally { _painting = false; }
    }

    private void CloseForecast()
    {
        StopDrops();
        _forecastIcons.Clear();
        _hourFill = null;
    }
}
