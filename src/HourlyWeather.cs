using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Oblivious.Core;
using Windows.Foundation;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace Oblivious;

public sealed partial class MainWindow
{
    private Canvas? _drops;
    private readonly List<(FrameworkElement Item,ScalarKeyFrameAnimation Animation)> _falls = [];

    private void DrawPrecipitationZones(Hour[] hours)
    {
        var pane = new Canvas { Width=_chartWidth,Height=_graphBase-_graphTop,
            Clip=new RectangleGeometry{Rect=new Rect(0,0,_chartWidth,_graphBase-_graphTop)} };
        for (int i=0; i<hours.Length; i++)
        {
            var h=hours[i];
            if (!(h.Precipitation > 0)) continue;
            double left=_axis.Edge(i), w=_axis.Edge(i+1)-left;
            var kind=ForecastTimeline.Kind(h.Rain,h.Snowfall);
            var tint = kind==PrecipitationKind.Snow ? 0x89BEFF : 0x449FE9;
            if (!Contrast)
                Plot(Curve,new Border {Width=w,Height=pane.Height,
                    Background=Gradient(Tint(tint,(byte)(27+Math.Min(h.Precipitation*15,40))),Tint(tint,2),true)},left,_graphTop);
        }
        Plot(Curve,pane,0,_graphTop);
        _drops=pane;
    }

    private void StopDrops()
    {
        foreach (var (item,animation) in _falls) item.StopAnimation(animation);
        _falls.Clear();
        _drops?.Children.Clear();
    }

    private void SyncPrecipitationMotion()
    {
        bool run = !_closed && !_atlasFull && InteractiveMotion && _hasFocus && HasBand && !_list && _drops != null &&
            _timeline != null && HourPlot.IsLoaded && HourPlot.ActualHeight > 0 && Forecast.Visibility==Visibility.Visible;
        if (run)
        {
            double y=HourPlot.TransformToVisual(Scroller).TransformPoint(new Point()).Y;
            run = y + HourPlot.ActualHeight > 0 && y < Scroller.ActualHeight;
        }
        if (!run) { if (_falls.Count>0) StopDrops(); return; }
        if (_falls.Count>0) return;
        var pane = _drops!;
        for (int i=0;i<Slots;i++)
        {
            var h = _timeline!.Samples[_offset+i];
            if (!(h.Precipitation > 0)) continue;
            int count = Math.Min(4,1+(int)Math.Ceiling(h.Precipitation));
            for (int j=0;j<count;j++)
            {
                bool snow = h.Snowfall>0 && (!(h.Rain>0) || j%2==0);
                FrameworkElement drop = snow ? Circle(3,Ink(0xD7F3FF,165)) :
                    new Border { Width=1.4, Height=12, CornerRadius=new CornerRadius(1),
                        Background=Gradient(Tint(0x91D2FD,0),Tint(0xA5DEFF,167),true) };
                double left = _axis.Edge(i), width=_axis.Edge(i+1)-left;
                Plot(pane,drop,left+width*(j+.48)/count,-13);
                var fall=Compositor.CreateScalarKeyFrameAnimation();
                fall.Target="Translation.Y";
                fall.Duration=TimeSpan.FromMilliseconds((snow ? 2850 : 1120)+(i*71+j*149)%527);
                fall.DelayTime=TimeSpan.FromMilliseconds((i*283+j*487)%1362);
                fall.IterationBehavior=AnimationIterationBehavior.Forever;
                fall.InsertKeyFrame(0,0);
                fall.InsertKeyFrame(1,(float)pane.Height+18,Compositor.CreateLinearEasingFunction());
                drop.StartAnimation(fall);
                _falls.Add((drop,fall));
            }
        }
    }

    private static ShapePath Droplet(double size,Brush color)
    {
        var (geo,path)=BeginPath(new Point(4,0));
        path.Segments.Add(new BezierSegment{Point1=new Point(3,3),Point2=new Point(0,6),Point3=new Point(0,8)});
        path.Segments.Add(new BezierSegment{Point1=new Point(0,13),Point2=new Point(8,13),Point3=new Point(8,8)});
        path.Segments.Add(new BezierSegment{Point1=new Point(8,6),Point2=new Point(5,3),Point3=new Point(4,0)});
        path.IsClosed=true;
        return new ShapePath { Width=size*.67,Height=size,Fill=color,Data=geo,Stretch=Stretch.Fill,VerticalAlignment=VerticalAlignment.Center };
    }

    private void DrawChances(Hour[] hours,double height)
    {
        double scale=TextScale,bar=(SlimPanel?20:24)*scale, y=(height+_graphBase-bar)*.5;
        static int Group(int n) => n < 0 ? -1 : n == 0 ? 0 : 1;
        for (int i=0;i<hours.Length;)
        {
            int first=i, type=Group(hours[i].RainChance);
            while (i < hours.Length && Group(hours[i].RainChance)==type) i++;
            double x=_axis.Edge(first)+1, w=Math.Max(1,_axis.Edge(i)-1-x);
            var block=new Grid { Width=w, Height=bar,CornerRadius=new CornerRadius(Math.Min(10*scale,w/2)),
                Background=Contrast?NormalBackground:type>0 ? (Dark ? Ink(0x315E9D,190) : Ink(0x2764A9)) :
                    type==0 ? (Dark ? Ink(0xFFFFFF,34) : Ink(0x5A7AA4,27)) : Ink(0,0),
                BorderBrush=Contrast ? NormalInk : Rule, BorderThickness=new Thickness(Contrast||type<0?1:0) };
            if(type==0)
            {
                // One clipped geometry per dry run, not a new element per diagonal.
                var lines = new PathGeometry();
                for(double p=0;p<w+bar;p+=5)
                {
                    double start=Math.Max(0,p-bar), end=Math.Min(w,p);
                    var line=new PathFigure{StartPoint=new Point(start,p-start)};
                    line.Segments.Add(new LineSegment{Point=new Point(end,p-end)});
                    lines.Figures.Add(line);
                }
                block.Children.Add(new ShapePath {Data=lines,Stroke=Contrast?NormalInk:Dark?Ink(0xDFE3F3,50):Ink(0x45608A,44),
                    StrokeThickness=1.45,Opacity=Contrast?.4:1});
            }
            Plot(Curve,block,x,y);
            double lastX=x-50*scale;
            void Percent(double center,int chance)
            {
                if (w<14 || center-lastX<44*scale) return;
                var ink=Contrast?NormalInk:type>0?Ink(0xFFFFFF):Quiet;
                var line=new StackPanel{Orientation=Orientation.Horizontal,Spacing=3};
                if(type>=0 && w>=36*scale) line.Children.Add(Droplet(12*scale,ink));
                var text=ForecastText(ChanceText(chance),SlimPanel ? 11 : 12,true);
                text.Foreground=ink;
                line.Children.Add(text);
                line.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                double labelWidth=Math.Min(w-2,Math.Ceiling(line.DesiredSize.Width));
                var fit=new Viewbox{Child=line,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Width=labelWidth,Height=Math.Min(bar-2,Math.Ceiling(line.DesiredSize.Height))};
                double a=Math.Clamp(center-fit.Width*.5,x,x+w-fit.Width);
                if(a+fit.Width*.5-lastX<42*scale)return;
                Plot(Curve,fit,a,y+(bar-fit.Height)/2);
                lastX=a+fit.Width*.5;
            }
            if(type<=0) Percent(x+w/2,type);
            else
            {
                if(w<=98*scale) Percent(x+w/2,hours[first..i].Max(h=>h.RainChance));
                else foreach(int j in _axis.Labels().Where(j=>j>=first && j<i)) Percent(_axis.Center(j),hours[j].RainChance);
                if(lastX<x)Percent(x+w/2,hours[first..i].Max(h=>h.RainChance));
            }
        }
    }

    private void DrawSolarEvents(Hour[] hours)
    {
        double s=TextScale;
        long start=hours[0].Instant, last=hours[^1].Instant;
        double previous=-1000;
        foreach(var day in _timeline.Dates)
        {
            void Solar(bool rise, long? stamp,DateTime? time)
            {
                if (!stamp.HasValue || !time.HasValue || stamp<start || stamp>last) return;
                double x=_axis.Center((stamp.Value-start)/3600d);
                double y=_graphBase-16*s;
                var strip=new StackPanel{ Orientation=Orientation.Horizontal,Spacing=4*s };
                var arrow=ForecastText(rise?"↑":"↓",13,true);
                arrow.Foreground=Accent;
                var mark=new Grid { Width=17*s,Height=15*s };
                // Keep the icon at the event instant. Reverse the caption near the far edge.
                var sun=LocalWeatherIcon(0,true,15*s);
                mark.Children.Add(sun);
                mark.Children.Add(new Border{Height=2*s,Width=14*s,CornerRadius=new CornerRadius(1),
                    Background=Contrast?NormalInk:Ink(0xF4AF37),VerticalAlignment=VerticalAlignment.Bottom});
                strip.Children.Add(arrow);
                strip.Children.Add(mark);
                strip.Children.Add(ForecastText(time.Value.ToString("HH:mm"),13,false,true));
                strip.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
                double w=strip.DesiredSize.Width;
                double before = arrow.DesiredSize.Width+strip.Spacing+mark.Width*.5;
                double startLabel=x-before;
                if (startLabel+w>_chartWidth-_chartRight-2)
                {
                    var label=strip.Children[2];strip.Children.RemoveAt(2);strip.Children.Insert(0,label);
                    startLabel=x-w+mark.Width*.5;
                }
                double left=Math.Clamp(startLabel,_chartLeft+1,Math.Max(_chartLeft+1,_chartWidth-_chartRight-w-2));
                AddLine(Curve,x,_graphBase-3,x,_graphBase,Quiet,1.3);
                if (left<previous+5) y-=21*s;
                Plot(Curve,strip,left,y-strip.DesiredSize.Height*.5);
                previous=left+w;
            }
            Solar(true,day.Daily.SunriseInstant,day.Daily.Sunrise);
            Solar(false,day.Daily.SunsetInstant,day.Daily.Sunset);
        }
    }
}
