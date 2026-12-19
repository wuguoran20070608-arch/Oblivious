using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace Oblivious;

public sealed partial class MainWindow
{
    private static Border Card(UIElement content, bool small = false) => new() {
        Style=(Style)Application.Current.Resources["PanelCard"],
        Padding=new Thickness(small ? 10 : 16,13,small ? 10 : 16,13), Child=content };

    private void DrawDetails()
    {
        if (_vm.Report is not {} w || _closed) return;
        Highlights.Children.Clear();
        var width = Highlights.ActualWidth;
        bool slim=width<565, narrow=width<485;
        Grid Tile(string label)
        {
            var panel=new Grid();
            panel.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            panel.RowDefinitions.Add(new RowDefinition());
            panel.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            At(panel, Text(label,15,true),0);
            return panel;
        }
        TextBlock Note(string value)
        {
            var t=Text(value,13);
            t.Foreground=Muted;
            return t;
        }
        var wind=Tile("风速");
        var left=new StackPanel { VerticalAlignment=VerticalAlignment.Center };
        left.Children.Add(Text(w.HasWind?$"{w.WindSpeed:0.#}":"—",slim?24:28,true));
        left.Children.Add(Note("km/h"));
        At(wind,left,0,1);
        if (w.HasDirection && w.HasWind && w.WindSpeed>=.5 && width/TextScale>=425)
            At(wind,new Viewbox {Child=Compass(w.WindDirection),Width=narrow?46:slim?56:72,HorizontalAlignment=HorizontalAlignment.Right},0,1);
        At(wind,Note(!w.HasWind?"风速暂无":w.WindSpeed<.5?"静风":!w.HasDirection?"风向暂无":$"{Direction(w.WindDirection)}  {w.WindDirection}°"),0,2);
        At(Highlights,Card(wind,slim),0);

        var humidity=Tile("相对湿度");
        At(humidity,Text($"{w.Humidity}%",slim?24:29,true),0,1);
        var ring = new Canvas { Width=62,Height=62 };
        Plot(ring,Circle(54,Ink(0,0),Divider,5),4,4);
        if(w.Humidity>0)
        {
            double angle=Math.Min(.99998,w.Humidity/100d)*Math.Tau;
            var (geo,arc)=BeginPath(new Point(31,6.5));
            arc.Segments.Add(new ArcSegment { Point=new Point(31+24.5*Math.Sin(angle),31-24.5*Math.Cos(angle)),
                Size=new Size(24.5,24.5), IsLargeArc=w.Humidity>50,SweepDirection=SweepDirection.Clockwise });
            ring.Children.Add(Stroke(geo,Gradient(Tint(0x51D9E7),Tint(0x268EF0),true),5));
        }
        var (drop,fig)=BeginPath(new Point(31,20));
        fig.Segments.Add(new BezierSegment{Point1=new Point(28,25),Point2=new Point(23,30),Point3=new Point(23,34)});
        fig.Segments.Add(new ArcSegment{Point=new Point(39,34),Size=new Size(8,8),SweepDirection=SweepDirection.Counterclockwise});
        fig.Segments.Add(new BezierSegment{Point1=new Point(39,30),Point2=new Point(34,25),Point3=new Point(31,20)});
        ring.Children.Add(new ShapePath {Data=drop,Fill=Ink(0x39A9F5)});
        if(width/TextScale>=430) At(humidity,new Viewbox{Child=ring,Width=slim?44:62,HorizontalAlignment=HorizontalAlignment.Right},0,1);
        // Magnus approximation with temperature in degrees Celsius.
        double gamma=Math.Log(Math.Max(.01,w.Humidity/100d)) + 17.62*w.Temperature/(243.12+w.Temperature);
        At(humidity,Note(w.Humidity==0?"露点  —":"露点约  "+_vm.Degree(243.12*gamma/(17.62-gamma))),0,2);
        At(Highlights,Card(humidity,slim),1);

        var day=w.Days[0];
        var sun=Tile("日出日落");
        var rise=day.Sunrise;
        var set=day.Sunset;
        var arcView=SunArc(w.Time,rise,set);
        At(sun,new Viewbox { Child=arcView,MaxHeight=73,Margin=new Thickness(0,6,0,0) },0,1);
        var times = new Grid();
        times.Children.Add(Note(SunTime(rise)));
        var end=Note(SunTime(set));end.HorizontalAlignment=HorizontalAlignment.Right;
        times.Children.Add(end);
        At(sun,times,0,2);
        At(Highlights,Card(sun,slim),2);

        More.Children.Clear();More.RowDefinitions.Clear();
        int cols=Root.ActualWidth/TextScale<406 ? 1:Root.ActualWidth/TextScale<800?2:4;
        Columns(More,Enumerable.Repeat(-1d,cols).ToArray());
        string Num(double x)=>double.IsFinite(x)?$"{x:0.#}":"—";
        var extras=new[] {
            ("紫外线指数","\uE706",Num(w.Uv),!double.IsFinite(w.Uv)?"暂无":w.Uv switch { <3=>"低",<6=>"中等",<8=>"高",<11=>"很高",_=>"极高" }),
            ("能见度","\uE7B3",Num(w.VisibilityKm),"km"),
            ("海平面气压","\uEC4A",$"{w.Pressure:0}","hPa"),
            ("近 15 分钟降水量","\uE753",Num(w.Precipitation),"mm")
        };
        for(int i=0;i<extras.Length;i++)
        {
            if(i%cols==0) More.RowDefinitions.Add(new RowDefinition());
            var (name,glyph,value,unit)=extras[i];
            var stack=new StackPanel {Spacing=8};
            var header=new StackPanel {Orientation=Orientation.Horizontal,Spacing=8};
            header.Children.Add(new FontIcon{Glyph=glyph,FontSize=16,Foreground=Muted});
            header.Children.Add(Text(name,14,true));
            stack.Children.Add(header);
            var reading=new StackPanel {Orientation=Orientation.Horizontal,Spacing=7};
            reading.Children.Add(Text(value,24,true));
            var u=Note(unit);u.Margin=new Thickness(0,5,0,0);
            reading.Children.Add(u);
            stack.Children.Add(reading);
            At(More,Card(stack),i%cols,i/cols);
        }
    }

    private Canvas Compass(int degrees)
    {
        var c=new Canvas{Width=76,Height=76};
        for(int i=0;i<60;i++)
        {
            var a=Math.Tau*i/60;
            double b=i%5==0?30:33;
            AddLine(c,38+Math.Sin(a)*b,38-Math.Cos(a)*b,38+Math.Sin(a)*36,38-Math.Cos(a)*36,
                i%5==0?Muted:Divider,i%5==0?1.45:1);
        }
        var north=Text("N",10,true);
        north.Foreground=Muted; Plot(c,north,34,7);
        var needle=new Canvas { Width=76,Height=76,RenderTransform=new RotateTransform { Angle=degrees, CenterX=38,CenterY=38 } };
        needle.Children.Add(new Polygon { Points=new PointCollection {new Point(38,12),new Point(32,38),new Point(44,38)},Fill=Ink(0x3A9EEC) });
        needle.Children.Add(new Polygon { Points=new PointCollection {new Point(38,64),new Point(32,38),new Point(44,38)},Fill=Ink(0x99B2C5) });
        c.Children.Add(needle);
        Plot(c,Circle(7,Ink(0xFFFFFF),Ink(0x4D97D2),2),34.5,34.5);
        return c;
    }

    private Canvas SunArc(DateTime time, DateTime? rise, DateTime? set)
    {
        var c=new Canvas {Width=176,Height=72};
        AddLine(c,3,59,173,59,Divider,1.5);
        if (rise is not { } a || set is not { } b || b<=a)
        {
            var note=Text("暂无完整时段",14);
            note.Foreground=Muted;Plot(c,note,44,23);
            return c;
        }
        Point PointAt(double t) => new(12+152*t,59-44*Math.Sin(Math.PI*t));
        var points=Enumerable.Range(0,51).Select(i=>PointAt(i/50d)).ToList();
        var shade=new Polygon {Fill=Gradient(Tint(0xFFB23E,90),Tint(0xFFB23E,4),true)};
        foreach(var pt in points) shade.Points.Add(pt);
        c.Children.Add(shade);
        var curve=new Polyline {Stroke=Ink(0xF4AB3D),StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round};
        foreach(var pt in points) curve.Points.Add(pt);
        c.Children.Add(curve);
        foreach(double x in new[]{12d,164d}) Plot(c,Circle(7,Ink(0xFFBA51)),x-3.5,55.5);
        if (time>=a && time<=b)
        {
            var pos=PointAt((time-a)/(b-a));
            Plot(c,Circle(24,Ink(0xFFBB3D,78)),pos.X-12,pos.Y-12);
            Plot(c,Circle(15,Ink(0xFFBA34),Ink(0xFFF4CE),2),pos.X-7.5,pos.Y-7.5);
        }
        return c;
    }
}
