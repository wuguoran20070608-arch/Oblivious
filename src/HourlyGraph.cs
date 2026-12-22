using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Oblivious.Core;
using Windows.Foundation;
using static Oblivious.WeatherViewModel;
using Metric = Oblivious.Core.ForecastMetric;

namespace Oblivious;

public sealed partial class MainWindow
{
    private ForecastAxis _axis;
    private double _chartLeft, _chartRight, _chartWidth, _graphTop, _graphBase;
    private double[] _mainY = [], _values = [], _extraValues = [];
    private bool HasBand => _metric == Metric.Overview;
    private bool TemperaturePage => _metric is Metric.Overview or Metric.Apparent;
    private bool RightAxis => Comparing && _metric is Metric.Precipitation or Metric.Humidity;
    private int LineInk => _metric switch
    {
        Metric.Precipitation => Dark ? 0x65DCFF : 0x075B8F, Metric.Wind => Dark ? 0x74C1FF : 0x155EAB,
        Metric.Humidity => Dark ? 0xFFE394 : 0xA34700, _ => Dark ? 0xFEF4CB : 0xA64325
    };
    private static int RainInk(PrecipitationKind kind) => kind switch
    {
        PrecipitationKind.Rain => 0x3B5BE4, PrecipitationKind.Snow => 0x86BFFF,
        PrecipitationKind.Mixed => 0x43CBEB, _ => 0x6998D7
    };
    private static int MetricColor(Metric metric, double data) => metric switch
    {
        Metric.Precipitation => 0x5684FF, Metric.Wind => 0x70B7FF, Metric.Humidity => 0x4FD7C7,
        Metric.Pressure => 0xBE95FC, Metric.Visibility => 0x67D994,
        Metric.Clouds => data switch { <20 => 0x3C80DF, <40 => 0x569CF0, <60 => 0x7DB8EF, <80 => 0xA6C7EB, _ => 0xD3E2F2 },
        Metric.Ultraviolet => data switch { <3 => 0x47D494, <6 => 0xF4DB51, <8 => 0xFF9D44, <11 => 0xFF644F, _ => 0xCE7BFF },
        _ => data switch { < -10 => 0x8695EF, < 2 => 0x88A9D9, < 5 => 0x91CDE9, < 9 => 0x93E2CD,
            < 14 => 0x87E4AA, < 19 => 0xC3DC84, < 24 => 0xF6D86D, < 29 => 0xFFB660, < 34 => 0xF58A61, _ => 0xF66362 }
    };

    private void DrawGraph(double width, double height)
    {
        _chartWidth = width;
        double scale = TextScale;
        _chartLeft = Math.Round((_metric is Metric.Pressure or Metric.Precipitation or Metric.Wind ? 50 : SlimPanel ? 38 : 45) * scale);
        _chartRight = RightAxis ? Math.Round(48*scale) : 1;
        double plotWidth = Math.Max(6,width-_chartLeft-_chartRight);
        _axis = ForecastAxis.Create(_chartLeft,plotWidth,Slots,scale,_shortRain);
        _graphTop = Math.Round((TemperaturePage ? SlimPanel ? 82 : 95 : SlimPanel ? 63 : 74)*scale);
        _graphBase = height - (HasBand ? (SlimPanel ? 34 : 41) * scale : 14*scale);
        PrepareColumns(width,_chartLeft,_chartRight);
        TimeCells.ColumnDefinitions[0].Width = new GridLength(1+_axis.Lead,GridUnitType.Star);
        var hours = _timeline.Samples[Range.First..Range.Limit];
        _values = _shortRain ? _timeline.ShortRain.Select(q=>q.Rate).ToArray() :
            hours.Select(h=>ForecastTimeline.Value(h,_metric)).ToArray();
        _extraValues = !Comparing ? [] : _metric switch
        {
            Metric.Precipitation => ForecastTimeline.Cumulative(_shortRain ?
                _timeline.ShortRain.Select(q=>q.Amount) : hours.Select(h=>h.Precipitation)),
            Metric.Humidity => hours.Select(h=>h.DewPoint).ToArray(),
            Metric.Wind => hours.Select(h=>h.Gust).ToArray(),
            Metric.Overview => hours.Select(h=>h.Apparent).ToArray(),
            Metric.Apparent => hours.Select(h=>h.Temperature).ToArray(),
            _ => []
        };
        var main = TemperaturePage ? _values.Select(DegreesValue).ToArray() : _values;
        var extra = TemperaturePage || _metric == Metric.Humidity ? _extraValues.Select(DegreesValue).ToArray() : _extraValues;
        var primary = ForecastScale.For(_metric,RightAxis ? main : main.Concat(extra),_vm.Prefs.Fahrenheit);
        var secondary = !RightAxis ? primary : ForecastScale.For(_metric == Metric.Humidity ?
            Metric.Overview : Metric.Precipitation,extra,_vm.Prefs.Fahrenheit);
        _mainY = main.Select(n=>primary.Project(n,_graphTop,_graphBase)).ToArray();
        var extraY = extra.Select(n=>secondary.Project(n,_graphTop,_graphBase)).ToArray();

        DrawHeader(hours);
        DrawGrid(width,height,primary,secondary);
        if (HasBand) DrawPrecipitationZones(hours);
        if (_metric is Metric.Clouds or Metric.Precipitation or Metric.Ultraviolet)
            DrawColumns(hours);
        else DrawTrend(_mainY,true);
        if (Comparing && extraY.Length > 0) DrawTrend(extraY,false);
        for (int i=0;i<Slots;i++)
        {
            if (!double.IsFinite(main[i]))
                GraphText("—",_axis.Center(i),_graphBase-11*scale,11);
        }
        if (!main.Any(double.IsFinite))
            GraphText("这一时段暂无数据",_chartLeft+plotWidth/2,(_graphTop+_graphBase)/2,14,true);
        if (HasBand)
        {
            DrawSolarEvents(hours);
            DrawChances(hours,height);
        }
    }

    private void GraphText(string text,double x,double center,double size=14,bool bold=false,Brush? ink=null,double maxWidth=0)
    {
        var label = ForecastText(text,size,bold,!bold);
        if (ink != null) label.Foreground = ink;
        label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        double w = Math.Ceiling(label.DesiredSize.Width)+1;
        if (maxWidth > 0 && w > maxWidth)
        {
            label.FontSize *= maxWidth/w;
            label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            w = Math.Ceiling(label.DesiredSize.Width)+1;
        }
        label.TextTrimming = TextTrimming.None;
        double start = Math.Clamp(x-w*.5,1,Math.Max(1,_chartWidth-w-1));
        Plot(Curve,label,start,center-label.DesiredSize.Height*.5);
    }

    private void DrawHeader(Hour[] hours)
    {
        double s = TextScale, top = _graphTop;
        double iconY = top - (TemperaturePage ? SlimPanel ? 34 : 41 : 18)*s;
        double timeY = iconY - (SlimPanel ? 20 : 23)*s;
        DateTime? previous = null;
        foreach (int i in _axis.Labels())
        {
            int actual = _offset+i;
            var q = _shortRain ? _timeline.ShortRain[i] : null;
            var h = q == null ? hours[i] : _timeline.Samples.LastOrDefault(h=>h.Instant<=q.Instant) ?? hours[0];
            var time = q?.Time ?? h.Time;
            double x = _axis.Center(i);
            bool now = !_shortRain && actual == _timeline.Current && !_vm.Report!.IsCached;
            bool dateChange = previous != null && previous != time.Date;
            if (dateChange || (previous == null && (!_rolling || _vm.Report!.IsCached || _shortRain)))
            {
                string date = _vm.Report!.IsCached || time.Day==1 ? time.ToString("M/d") : $"{time.Day}日{Weekday(time)}";
                GraphText(date,x,12*s,SlimPanel ? 10.5 : 11.5,false,null,_axis.Stride*_axis.Step-4);
            }
            previous = time.Date;
            GraphText(now ? "当前" : time.ToString("HH:mm"),x,timeY,SlimPanel ? 12.5 : 14,now,null,_axis.Stride*_axis.Step-4);
            if (_metric == Metric.Wind)
            {
                if (double.IsFinite(h.WindSpeed) && h.WindSpeed < .5) GraphText("静",x,iconY,12);
                else if (double.IsFinite(h.WindSpeed) && double.IsFinite(h.WindFrom))
                {
                    // The tip points in the direction of travel. Text reports the bearing of origin.
                    var arrow = new Polygon { Width=16*s, Height=20*s, Fill=Fg, Stretch=Stretch.Fill,
                        Points={new Point(8,0),new Point(15,20),new Point(8,15),new Point(1,20)},
                        RenderTransformOrigin=new Point(.5,.5), RenderTransform=new RotateTransform{Angle=h.WindFrom+180} };
                    Plot(Curve,arrow,x-8*s,iconY-10*s);
                }
                else GraphText("—",x,iconY);
            }
            else if (_metric == Metric.Ultraviolet && h.Uv > 0)
                Plot(Curve,ForecastIcon(0,true,22*s),x-11*s,iconY-11*s);
            else
            {
                double side = (SlimPanel ? 19 : 22)*s;
                int code = q is { Amount:>0 } ? (q.Kind == PrecipitationKind.Snow ? 71 : 61) : h.Code;
                if (code >= 0) Plot(Curve,ForecastIcon(code,h.IsDay,side),x-side/2,iconY-side/2);
                else GraphText("—",x,iconY);
            }
            if (TemperaturePage) GraphText(Degrees(_values[i]),x,top-16*s,SlimPanel?12.5:14);
        }
    }

    private void DrawGrid(double width,double height,ForecastScale primary,ForecastScale other)
    {
        double left = _chartLeft, end = width-_chartRight, scale=TextScale;
        var faint = Contrast ? NormalInk : Dark ? Ink(0xC2DAFF,21) : Ink(0x40689B,30);
        void RuleLine(double x,double y,double x2,double y2,bool dashed)
        {
            var line = new Line { X1=x,Y1=y,X2=x2,Y2=y2,Stroke=dashed ? faint : Rule,StrokeThickness=1 };
            if (dashed) line.StrokeDashArray=new DoubleCollection { 3,2 };
            Curve.Children.Add(line);
        }
        RuleLine(left,0,left,height,false);
        if (RightAxis) RuleLine(end,0,end,height,false);
        foreach(int label in _axis.Labels())
            RuleLine(_axis.Center(label),_graphTop,_axis.Center(label),HasBand?height:_graphBase,true);
        string unit = _metric switch
        {
            Metric.Precipitation => "mm/h", Metric.Visibility => "km", Metric.Wind => "km/h", Metric.Pressure => "hPa",
            Metric.Ultraviolet => "UV", _ => ""
        };
        if (unit.Length > 0) GraphText(unit,left/2,_graphTop-23*scale,12,false,null,left-6);
        if (RightAxis) GraphText(_metric == Metric.Humidity ? _vm.Unit : "mm",end+_chartRight/2,_graphTop-23*scale,
            12,false,Contrast ? NormalInk : Ink(LineInk));
        for (int i=0;i<=primary.Divisions;i++)
        {
            var y = _graphBase-(_graphBase-_graphTop)*i/primary.Divisions;
            RuleLine(left,y,end,y,i!=0 && i!=primary.Divisions);
            string suffix = TemperaturePage ? "°" : _metric is Metric.Humidity or Metric.Clouds ? "%" : "";
            double size = SlimPanel ? 11 : 13;
            GraphText(Formatted(primary.Min + i*primary.Step,suffix,"0.##"),left*.5,y,size,false,null,left-5);
            if (RightAxis) GraphText(Formatted(other.Min+i*other.Step,_metric == Metric.Humidity?"°":"","0.##"),
                end+_chartRight*.5,y,size,false,Contrast ? NormalInk : Ink(LineInk),_chartRight-5);
        }
    }

    private void DrawColumns(Hour[] hours)
    {
        for (int i=0;i<Slots;i++)
        {
            if (!double.IsFinite(_mainY[i])) continue;
            var kind = _shortRain ? _timeline.ShortRain[i].Kind : ForecastTimeline.Kind(hours[i].Rain,hours[i].Snowfall);
            var color = _metric == Metric.Precipitation ? RainInk(kind) : MetricColor(_metric,_values[i]);
            double w = Math.Clamp(_axis.Step*.68,3,34*TextScale);
            double height = Math.Max(_values[i]>0 ? 3 : 1.5,_graphBase-_mainY[i]);
            double r = Math.Min(w/2,height/2);
            var bar = new Border { Width=w,Height=height,CornerRadius=new CornerRadius(r,r,0,0),
                Background=Contrast ? NormalInk : Gradient(Tint(color),Tint(color,145),true) };
            Plot(Curve,bar,_axis.Center(i)-w/2,_graphBase-height);
        }
    }
}
