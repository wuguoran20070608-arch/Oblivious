using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Oblivious.Core;
using Windows.Foundation;
using static Oblivious.Core.WeatherService;
using Metric = Oblivious.Core.ForecastMetric;

namespace Oblivious;

public sealed partial class MainWindow
{
    private void DrawFooter(double width)
    {
        ChartLegend.Children.Clear();
        MoonInfo.Children.Clear();
        ChartNote.Visibility=Visibility.Collapsed;
        MoonInfo.Visibility=Show(!_list && HasBand);
        ChartLegend.Visibility=Show(!_list);
        ChartLegend.Orientation=Orientation.Vertical;
        ChartLegend.Spacing=4;
        Grid.SetColumnSpan(ChartLegend,HasBand ? 1 : 2);
        ChartFooter.Visibility=Show(!_list);
        if (_list) return;
        double scale=TextScale;
        double available=width-(HasBand?116*scale:0);
        double used=0;
        StackPanel? row=null;
        var legend=new List<string>();
        void Key(string name,Brush brush,bool line=false)
        {
            legend.Add(name);
            if (Contrast) brush=NormalInk;
            var item=new StackPanel{Orientation=Orientation.Horizontal,Spacing=7,VerticalAlignment=VerticalAlignment.Center};
            if (line)
                item.Children.Add(new Line {X1=0,X2=15, Y1=2,Y2=2,Stroke=brush,StrokeThickness=2.8,
                    StrokeDashArray=Contrast?new DoubleCollection{2,1}:null,VerticalAlignment=VerticalAlignment.Center});
            else item.Children.Add(Circle(12,brush));
            item.Children.Add(ForecastText(name,SlimPanel ? 12 : 14,false,true));
            item.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            if (row == null || used+item.DesiredSize.Width>available)
            {
                row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=SlimPanel?13:21};
                ChartLegend.Children.Add(row);
                used=0;
            }
            row.Children.Add(item);
            used+=item.DesiredSize.Width+row.Spacing;
        }
        string note="";
        switch (_metric)
        {
            case Metric.Overview:
            case Metric.Apparent:
                var color=Gradient(Tint(0xF6A065),Tint(0x80ADFF));
                color.GradientStops.Insert(1,new GradientStop {Color=Tint(0xFFE375),Offset=.29});
                color.GradientStops.Insert(2,new GradientStop {Color=Tint(0x9AE9D5),Offset=.66});
                Key(HasBand ? "温度" : "体感温度",color);
                if(HasBand)DrawMoon();
                break;
            case Metric.Precipitation:
                Key("雨",Ink(RainInk(PrecipitationKind.Rain)));
                Key("降雪",Ink(RainInk(PrecipitationKind.Snow)));
                Key("雨夹雪",Ink(RainInk(PrecipitationKind.Mixed)));
                if (Enumerable.Range(0,Slots).Any(i=>_values[i]>0 && (_shortRain?_timeline.ShortRain[i].Kind:
                    ForecastTimeline.Kind(_timeline.Samples[_offset+i].Rain,_timeline.Samples[_offset+i].Snowfall))==PrecipitationKind.Unspecified))
                    Key("未分类",Ink(RainInk(PrecipitationKind.Unspecified)));
                note=_shortRain?"15 分钟模型预报，部分地区为插值。柱高按每小时强度换算，累计量按 15 分钟相加。":
                    "柱高表示标注时刻前一小时的降水强度，雨雪均按水当量计算。";
                if(Comparing && !_shortRain)note+="累计量从图中第一个时段算起。";
                break;
            case Metric.Clouds:
                foreach (var (value,name) in new[]{(0,"0–19%"),(20,"20–39%"),(40,"40–59%"),(60,"60–79%"),(80,"80–100%")})
                    Key(name,Ink(MetricColor(_metric,value)));
                break;
            case Metric.Ultraviolet:
                foreach (var value in new[]{0,3,6,8,11}) Key(ForecastTimeline.UvGrade(value),Ink(MetricColor(_metric,value)));
                break;
            default:
                int tint=MetricColor(_metric,0);
                Key(_metric==Metric.Pressure?"海平面气压":Metrics[(int)_metric],Gradient(Tint(tint),Tint(tint,96),true));
                if (_metric==Metric.Wind) note="箭头指向风吹去的方向，风向文字表示来向。";
                break;
        }
        if (Comparing) Key(CompareLabels[(int)_metric],Ink(LineInk),true);
        if (_dayIndex < _timeline.Today) note="历史模型数据。"+note;
        if (!_timeline.Dates[_dayIndex].Complete && !_rolling) note="此日期仅含部分时段。"+note;
        if (note.Length>0)
        {
            ChartNote.Text=note; ChartNote.Foreground=Quiet;
            ChartNote.Visibility=Visibility.Visible;
        }
        AutomationProperties.SetName(ChartLegend,"图例，"+string.Join("，",legend));
    }

    private void DrawMoon()
    {
        var day=_timeline.Dates[_dayIndex];
        var evening=_timeline.Samples[day.Range.First..day.Range.Limit].MinBy(h=>Math.Abs(18-h.Time.Hour))!;
        if (evening.Instant==0) return;
        var phase=MoonPhase.At(evening.Instant);
        double r=8*TextScale;
        var disk=new Grid{Width=2*r,Height=2*r};
        disk.Children.Add(Circle(2*r,Contrast?NormalBackground:Ink(Dark?0x505575:0x7088A9),Contrast?NormalInk:null,1));
        var polygon=new Polygon{Fill=Contrast?NormalInk:Ink(Dark?0xFFE451:0xFFCD47)};
        // Terminator is the projection of a half ellipse onto the visible disc.
        for(int k=0;k<=60;k++)
        {
            double theta=Math.PI*(k<=30?k:60-k)/30;
            double extent=k<=30?1:1-2*phase.Lit;
            double x=(phase.Waxing?1:-1)*extent*Math.Sin(theta);
            polygon.Points.Add(new Point(r*(1+x),r*(1-Math.Cos(theta))));
        }
        disk.Children.Add(polygon);
        MoonInfo.Children.Add(disk);
        if(PanelWidth/TextScale>355)MoonInfo.Children.Add(ForecastText("月相",SlimPanel?12:14,false,true));
        MoonInfo.Children.Add(ForecastText(phase.Name,SlimPanel?12:14,true));
        string tip=$"{evening.Time:M月d日 HH:mm} 估算月相，{phase.Name}，照明比例约 {phase.Lit:P0}";
        ToolTipService.SetToolTip(MoonInfo,tip);
        AutomationProperties.SetName(MoonInfo,tip);
    }

    private void ShowCursor()
    {
        HourDetail.Children.Clear();
        if (_list || _timeline == null || _axis.Count != Slots || _mainY.Length != Slots) return;
        if (SelectedColumn>=0 && SelectedColumn<Slots && HourFocused)
        {
            double left=_axis.Edge(SelectedColumn);
            var outline=new Border{Width=Math.Max(2,_axis.Edge(SelectedColumn+1)-left),Height=_graphBase-_graphTop,
                CornerRadius=new CornerRadius(6),BorderBrush=Contrast?NormalInk:Accent,BorderThickness=new Thickness(2)};
            Plot(HourDetail,outline,left,_graphTop);
        }
        int col=_hovered>=0 ? _hovered : _pinned ? SelectedColumn : -1;
        if(col < 0 || col >= Slots) return;
        double x=_axis.Center(col), y=_mainY[col], s=TextScale;
        bool valid=double.IsFinite(y);
        if(!valid)y=(_graphTop+_graphBase)/2;
        var leader=new Line {X1=x,X2=x,Y1=_graphTop,Y2=_graphBase,Stroke=Contrast?NormalInk:Dark?Ink(0xE5F3FF,170):Ink(0x264975,170),
            StrokeDashArray=new DoubleCollection{2.5,2.5},StrokeThickness=1.5};
        HourDetail.Children.Add(leader);
        if (valid) Plot(HourDetail,Circle(12,Contrast?NormalBackground:Ink(0x243653),Contrast?NormalInk:Ink(0xFFFFFF),2),x-6,y-6);

        var body = new StackPanel {Spacing=2*s,HorizontalAlignment=HorizontalAlignment.Center};
        var bubble = new Border { Background=Contrast ? NormalBackground : Dark ? Ink(0xE7ECFA,242) : Ink(0x253858,246),
            BorderBrush=Contrast ? NormalInk : Ink(0xFFFFFF,94),BorderThickness=new Thickness(1),
            Padding=new Thickness(9*s,7*s,9*s,8*s), CornerRadius=new CornerRadius(14), Child=body };
        Brush primary=Contrast ? NormalInk : Ink(Dark?0x101C33:0xFFFFFF);
        Brush detail=Contrast ? NormalInk : Ink(Dark?0x43516B:0xD0E1FB);
        void Label(string value, bool large=false)
        {
            var label=ForecastText(value,large?16:12.5,large);
            label.HorizontalAlignment=HorizontalAlignment.Center;
            label.Foreground=large?primary:detail;
            body.Children.Add(label);
        }
        int idx=_offset+col;
        if (_shortRain)
        {
            var sample=_timeline.ShortRain[col];
            Label(sample.Time.ToString("HH:mm"));
            Label(Formatted(sample.Rate," mm/h","0.##"),true);
            Label("15 分钟 "+Formatted(sample.Amount," mm","0.##"));
        }
        else
        {
            var h=_timeline.Samples[idx];
            bool repeated=idx>0 && h.Time==_timeline.Samples[idx-1].Time;
            Label(h.Time.ToString("HH:mm")+(repeated?" ②":""));
            if(h.Code>=0)body.Children.Add(ForecastIcon(h.Code,h.IsDay,22*s));
            Label(ValueLabel(_values[col],_metric),true);
            switch(_metric)
            {
                case Metric.Overview:
                case Metric.Precipitation:
                    var chance=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Spacing=3};
                    chance.Children.Add(Droplet(11*s,detail));
                    var value=ForecastText(ChanceText(h.RainChance),12.5);
                    value.Foreground=detail;
                    chance.Children.Add(value);
                    body.Children.Add(chance);
                    break;
                case Metric.Wind:
                    Label(WindSource(h));
                    break;
                case Metric.Ultraviolet:Label(ForecastTimeline.UvGrade(h.Uv));break;
            }
        }
        if(Comparing && col<_extraValues.Length)
        {
            var v=_extraValues[col];
            string label=_metric switch
            {
                Metric.Precipitation => Formatted(v," mm","0.##"), Metric.Wind => Formatted(v," km/h"), _ => Degrees(v)
            };
            Label(CompareLabels[(int)_metric]+" "+label);
        }
        bubble.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        double w=bubble.DesiredSize.Width, height=bubble.DesiredSize.Height;
        double top=y-height-12;
        if(top<3)top=y+12;
        top=Math.Clamp(top,2,Math.Max(2,HourPlot.Height-height-2));
        double near=Math.Max(2,_chartLeft+13), far=_chartWidth-w-Math.Max(14,_chartRight+8);
        double start=Math.Clamp(x-w*.5,near,Math.Max(near,far));
        if (x<near || x>far+w) top=Math.Clamp(y-height/2,2,Math.Max(2,HourPlot.Height-height-2));
        Plot(HourDetail,bubble,start,top);
    }
}
