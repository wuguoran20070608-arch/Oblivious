using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Oblivious.Core;
using Windows.Foundation;
using Windows.System;
using static Oblivious.WeatherViewModel;
using Metric = Oblivious.Core.ForecastMetric;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace Oblivious;

public sealed partial class MainWindow
{
    private int DatesInView
    {
        get
        {
            double width = PanelWidth / TextScale;
            int count = width switch
            {
                >= 1210 => 7, >= 885 => 6, >= 603 => 5, >= 503 => 4, >= 365 => 3, >= 223 => 2, _ => 1
            };
            if (_metric is not (Metric.Overview or Metric.Clouds))
                count = Math.Min(count, Math.Max(1, (int)(width/139)));
            return Math.Min(_timeline.Dates.Length, count);
        }
    }

    private void RevealDate()
    {
        int size = DatesInView;
        _firstDate = Math.Clamp(_firstDate, Math.Max(0, _dayIndex - size + 1), _dayIndex);
        _firstDate = Math.Min(_firstDate, _timeline.Dates.Length - size);
    }

    private void SlideDates(int direction)
    {
        if (_timeline == null || direction == 0) return;
        int step = Math.Max(1, DatesInView - 1);
        _firstDate = Math.Clamp(_firstDate + step * direction, 0, _timeline.Dates.Length - DatesInView);
        DrawDates(); DrawSurface();
    }

    private void SelectDate(int index, bool focus = false, bool reveal = false)
    {
        if (_timeline == null || index < 0 || index >= _timeline.Dates.Length) return;
        _rolling = _shortRain = false;
        _pinned = false; _hovered = -1;
        _dayIndex = index;
        _selectedHour = Range.First;
        _listStart = -1;
        RevealDate(); DrawHours(); ForecastFeedback();
        if (focus) ((Button)DateCards.Children[index - _firstDate]).Focus(FocusState.Keyboard);
        if (reveal) RevealForecastPanel();
    }

    private void ToCurrent()
    {
        if (_timeline == null) return;
        _rolling = true; _shortRain = _pinned = false;
        _hovered = -1; _dayIndex = _timeline.Today; _selectedHour = _timeline.Current;
        _listStart = -1; _firstDate = Math.Max(0,_dayIndex - 1);
        RevealDate(); DrawHours(); ForecastFeedback();
    }

    private int _lastCapacity;
    private void DrawDates()
    {
        int count = DatesInView;
        if (count != _lastCapacity)
        {
            if (_rolling && (_lastCapacity <= 1 || _firstDate == _timeline.Today))
                _firstDate = Math.Max(0,_dayIndex-1);
            RevealDate();
            _lastCapacity = count;
        }
        _firstDate = Math.Clamp(_firstDate, 0, _timeline.Dates.Length - count);
        int selected = _dayIndex - _firstDate;
        bool grow = selected >= 0 && selected < count && count > 1 && _metric == Metric.Overview;
        double width = PanelWidth;
        double gap = SlimPanel ? 9 : count==7 ? 14 : 10;
        double factor = grow ? SlimPanel ? 1.40 : width >= 1210 ? 1.45 : 1.35 : 1;
        double normal = (width - gap * (count-1)) / (count - 1 + factor);
        double h = Math.Ceiling((SlimPanel ? 100 : width >= 1210 ? 124 : 120) * TextScale);
        if (_metric is not (Metric.Overview or Metric.Clouds)) h = Math.Max(h, Math.Ceiling(113 * TextScale));
        DateLane.Height = h + (SlimPanel ? 10 : 12);
        DateCards.Spacing = gap;
        while (DateCards.Children.Count > count) DateCards.Children.RemoveAt(DateCards.Children.Count - 1);
        while (DateCards.Children.Count < count)
        {
            var b = ForecastButton();
            b.CornerRadius = new CornerRadius(SlimPanel ? 13 : 16);
            b.Click += (_,_) => SelectDate((int)b.Tag, b.FocusState == FocusState.Keyboard,true);
            b.KeyDown += (_,e) =>
            {
                int index = (int)b.Tag;
                int next = e.Key switch
                {
                    VirtualKey.Left => index-1, VirtualKey.Right => index+1,
                    VirtualKey.Home => 0, VirtualKey.End => _timeline.Dates.Length-1, _ => -1
                };
                if (next < 0 || next >= _timeline.Dates.Length) return;
                e.Handled = true; SelectDate(next,true,true);
            };
            DateCards.Children.Add(b);
        }
        double consumed = 0, cursor = 0;
        for (int i = 0; i < count; i++)
        {
            bool active = selected == i;
            var b = (Button)DateCards.Children[i];
            int index = i + _firstDate;
            var d = _timeline.Dates[index];
            b.Tag = index;
            cursor += normal*(active ? factor : 1);
            b.Width = Math.Max(1,(i + 1 == count ? width : Math.Round(cursor)) - consumed);
            cursor += gap;
            consumed += b.Width + gap;
            b.Height = h;
            b.IsTabStop = i == Math.Clamp(selected, 0, count-1);
            b.Background = active ? Ink(0,0) : TileFill;
            b.Foreground = active ? Fg : Quiet;
            b.Content = DateFace(d, b.Width, h, active, out string description);
            string label = $"{d.Date:yyyy年M月d日} {Weekday(d.Date)}　{description}";
            if (index < _timeline.Today) label += "　历史模型数据";
            if (!d.Complete) label += "　仅有部分时段";
            AutomationProperties.SetName(b,label);
            AutomationProperties.SetItemStatus(b,active ? "已选择" : "未选择");
            ToolTipService.SetToolTip(b,label);
        }
        DatesPrev.Visibility = Show(_firstDate > 0);
        DatesNext.Visibility = Show(_firstDate + count < _timeline.Dates.Length);
    }

    private FrameworkElement DateFace(ForecastDate day, double width, double height, bool active, out string description)
    {
        double zoom = TextScale;
        bool compact = width / zoom < 136;
        double inset = compact ? 9 : 12;
        if (DatesInView <= 2) inset = 19;
        double avail = width - 2*inset;
        int diff = (day.Date - _vm.Report!.Time.Date).Days;
        string dayName = _vm.Report.IsCached ? Weekday(day.Date) : diff switch
        {
            -1 => "昨天", 0 => "今天", _ => Weekday(day.Date)
        };
        var root = new Grid { Padding = new Thickness(inset, (SlimPanel ? 7 : 12)*zoom, inset, 6*zoom),
            RowSpacing = 3*zoom };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        var header = new Grid();
        bool month = _vm.Report.IsCached || day.Date.Day == 1;
        var number = ForecastText(day.Date.ToString(month ? "M/d" : "dd"),compact ? 14 : 16,true,!active);
        var week = ForecastText(dayName,compact ? 13 : 14,active,!active);
        week.HorizontalAlignment = HorizontalAlignment.Right;
        header.Children.Add(number);header.Children.Add(week);
        At(root,header,0);
        if (Contrast)
        {
            root.BorderBrush = NormalInk;
            root.BorderThickness = new Thickness(active ? 3 : 1);
            root.CornerRadius = new CornerRadius(14);
        }
        if (_metric == Metric.Overview)
        {
            var face = new Grid { ColumnSpacing = 3, VerticalAlignment = VerticalAlignment.Center };
            double temperatureWidth = Math.Min(avail*.45, (_vm.Prefs.Fahrenheit ? 48 : 41)*zoom);
            Columns(face, -1, temperatureWidth);
            var data = day.Daily;
            var temperatures = new StackPanel { Spacing = (compact ? 4 : 7)*zoom, VerticalAlignment = VerticalAlignment.Center };
            foreach (bool upper in new[] {true,false})
            {
                string label = Degrees(upper ? data.High : data.Low);
                double size = Math.Min(compact ? 16 : 18, (temperatureWidth-1) / (zoom * (label.Length > 3 ? 2.2 : 1.65)));
                var t = ForecastText(label, size, upper, !upper);
                t.HorizontalAlignment = HorizontalAlignment.Center;
                temperatures.Children.Add(t);
            }
            At(face,temperatures,1);
            double icons = avail - temperatureWidth - 3;
            if (active && day.DayCode >= 0 && day.NightCode >= 0)
            {
                double size = Math.Min((compact ? 40 : 50)*zoom, icons/1.92);
                var sky = new Grid { Width = 1.92*size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
                for (int k = 1; k >= 0; k--)
                {
                    bool isDay = k == 0;
                    var disk = new Border { Width = size,Height = size, CornerRadius = new CornerRadius(size/2),
                        HorizontalAlignment = isDay ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                        Background = isDay ? Gradient(Tint(0xBDD9FF),Tint(0xEFF7FF),true) : Ink(0x244382),
                        Child = ForecastIcon(isDay ? day.DayCode : day.NightCode,isDay,size*.61) };
                    sky.Children.Add(disk);
                }
                At(face,sky,0);
            }
            else
            {
                bool daytime = day.DayCode >= 0;
                int code = daytime ? data.Code : day.NightCode;
                At(face,ForecastIcon(code,daytime,Math.Min(icons,(compact ? 42 : 51)*zoom)),0);
            }
            At(root,face,0,1);
            description = $"最高 {Degrees(data.High)}  最低 {Degrees(data.Low)}  白天 {WeatherService.Describe(day.DayCode)}  夜晚 {WeatherService.Describe(day.NightCode)}";
        }
        else if (_metric == Metric.Clouds)
        {
            var face = new Grid { ColumnSpacing=3, VerticalAlignment=VerticalAlignment.Center };
            Columns(face,-1,-1);
            for (int k=0;k<2;++k)
            {
                var side = new StackPanel { Spacing=3,HorizontalAlignment=HorizontalAlignment.Center };
                var icon = ForecastIcon(k==0?day.DayCode:day.NightCode,k==0,(compact?28:33)*zoom);
                var text=ForecastText(Formatted(k==0?day.DayCloud:day.NightCloud,"%","0"),compact?13:15,true);
                text.HorizontalAlignment=HorizontalAlignment.Center;
                side.Children.Add(icon); side.Children.Add(text);
                At(face,side,k);
            }
            description=$"平均云量  白天 {Formatted(day.DayCloud,"%","0")}  夜间 {Formatted(day.NightCloud,"%","0")}";
            At(root,face,0,1);
        }
        else
        {
            var (low,high) = _timeline.Bounds(day,_metric);
            string upper = ValueLabel(high,_metric), lower = ValueLabel(low,_metric), detail = "";
            double level = high;
            switch (_metric)
            {
                case Metric.Precipitation:
                    level = day.Daily.TotalMm;
                    upper = Formatted(level," mm","0.##");
                    lower = "降水 " + ChanceText(day.Daily.RainChance);
                    detail = "日累计 · 最高概率";
                    break;
                case Metric.Wind:
                    var gust = _timeline.Samples.Skip(day.Range.First).Take(day.Range.Count).Select(h=>h.Gust)
                        .Where(double.IsFinite).DefaultIfEmpty(double.NaN).Max();
                    detail = "阵风 " + Formatted(gust," km/h","0");
                    break;
                case Metric.Ultraviolet:
                    upper = Formatted(high, "", "0.#"); lower = ForecastTimeline.UvGrade(high); break;
                case Metric.Visibility:
                    detail = !double.IsFinite(low) ? "" : low switch { <1=>"最低 · 很差", <4=>"最低 · 较差", <10=>"最低 · 一般", _=>"最低 · 良好" };
                    break;
            }
            description=$"{Metrics[(int)_metric]}  {upper}  {lower}  {detail}".Trim();
            var body = new Grid { ColumnSpacing=4, VerticalAlignment=VerticalAlignment.Center };
            bool hasBar = avail/zoom >= 108;
            Columns(body,-1,hasBar ? 12*zoom : 0);
            var nums = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
            void AddValue(string label,double desired,bool bold,bool muted)
            {
                var caption = ForecastText(label,desired,bold,muted);
                var fit = new Viewbox { Child=caption,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
                    HorizontalAlignment=HorizontalAlignment.Left,MaxWidth=avail-(hasBar ? 12*zoom : 0)-5, Height=(desired+5)*zoom };
                nums.Children.Add(fit);
            }
            AddValue(upper,17,true,false);
            AddValue(lower,15,false,true);
            if (detail.Length > 0) AddValue(detail,12,false,true);
            At(body,nums,0);
            if (hasBar)
            {
                double barHeight = 56*zoom;
                double ratio = _metric switch
                {
                    Metric.Humidity => level/100, Metric.Pressure => (level-970)/80,
                    Metric.Ultraviolet => level/12, Metric.Visibility => level/50,
                    Metric.Wind => level/45, Metric.Precipitation => level/30, _ => (level+25)/70
                };
                var track = new Grid { Height=barHeight, Background=Subtle, CornerRadius=new CornerRadius(8) };
                if (double.IsFinite(ratio) && ratio > 0)
                    track.Children.Add(new Border { Height=Math.Clamp(barHeight*ratio,4,barHeight),VerticalAlignment=VerticalAlignment.Bottom,
                        CornerRadius=new CornerRadius(8),Background=Contrast ? NormalInk : Ink(MetricColor(_metric,level)) });
                At(body,track,1);
            }
            At(root,body,0,1);
        }
        return root;
    }

    // Draw the tab and the panel as one outline. Two concave corners replace stacked translucent borders.
    private void DrawSurface()
    {
        double width = ForecastBody.ActualWidth, height = ForecastBody.ActualHeight;
        double top = DateLane.Height;
        if (width < 80 || height <= top || DateCards.Children.Count == 0) return;
        int i = _dayIndex - _firstDate;
        bool visible = i >= 0 && i < DateCards.Children.Count;
        double x = 0, right = 0;
        if (visible)
        {
            for (int j=0;j<i;j++) x += ((Button)DateCards.Children[j]).Width + DateCards.Spacing;
            right = x + ((Button)DateCards.Children[i]).Width;
        }
        const double r=16;
        double leftR = !visible || x>1 ? r : 0, rightR = !visible || right<width-1 ? r : 0;
        var (geo,path)=BeginPath(new Point(0,top+leftR));
        void Line(double a,double b) => path.Segments.Add(new LineSegment{Point=new Point(a,b)});
        void Arc(double ax,double ay,double bx,double by) => path.Segments.Add(new QuadraticBezierSegment{
            Point1=new Point(ax,ay),Point2=new Point(bx,by)});
        if (leftR>0) Arc(0,top,leftR,top);
        if (visible)
        {
            if (leftR>0) {Line(x-r,top);Arc(x,top,x,top-r);}
            Line(x,r);Arc(x,0,x+r,0);Line(right-r,0);Arc(right,0,right,r);
            if (rightR>0) {Line(right,top-r);Arc(right,top,right+r,top);}
            else Line(width,top);
        }
        if (rightR>0) {Line(width-r,top);Arc(width,top,width,top+r);}
        Line(width,height-r);Arc(width,height,width-r,height);
        Line(r,height);Arc(0,height,0,height-r);
        path.IsClosed=true;
        ForecastSurface.Children.Clear();
        ForecastSurface.Children.Add(new ShapePath
        {
            Data=geo,Fill=Contrast ? NormalBackground : Dark ?
                Gradient(Tint(0x424163),Tint(0x272D50),true) : Gradient(Tint(0xFEFEFF),Tint(0xF5F9FF),true),
            Stroke=Contrast ? NormalInk : null,StrokeThickness=Contrast ? 2 : 0
        });
    }
}
