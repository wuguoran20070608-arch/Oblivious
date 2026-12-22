using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using VectorPath = Microsoft.UI.Xaml.Shapes.Path;

using Oblivious.Core;
namespace Oblivious;

// All coordinates are WinUI effective pixels. Hit testing uses the same domain as rendering.
internal static class TrendPlot
{
    internal const double Right = 12;
    const double Top = 20, Footer = 36;
    static readonly string[] MonthNames = ["一月","二月","三月","四月","五月","六月","七月","八月","九月","十月","十一月","十二月"];

    internal static double Left(int metric, bool small) => metric switch {
        1 => small ? 46 : 56, 2 => small ? 47 : 63, 3 => small ? 48 : 88, _ => small ? 42 : 54
    };

    readonly record struct Domain(double Min, double Max, double Tick, bool HasData)
    {
        public double Map(double height, double value) =>
            Top + (Max - value) * (height - Footer - Top) / (Max - Min);
    }

    static Domain Scale(PlotSpec spec)
    {
        double lo = 0, hi = 0;
        bool any = false;
        void Add(double? item)
        {
            if (item is not double v || !double.IsFinite(v)) return;
            lo = Math.Min(lo,v); hi = Math.Max(hi,v); any = true;
        }
        foreach (var d in spec.Dots)
        {
            if (!d.Future || spec.Future)
            {
                if (spec.High) Add(d.Upper);
                if (spec.Low) Add(d.Lower);
            }
            if (spec.Normal) { Add(d.AvgUpper); Add(d.AvgLower); }
            if (spec.Band) { Add(d.P10); Add(d.P90); }
        }
        if (spec.Metric == 2) return new(0,100,20,any);
        if (hi == lo) hi = spec.Metric == 1 ? 1 : 10;
        var target = (hi-lo)/6.0;
        var unit = Math.Pow(10,Math.Floor(Math.Log10(target)));
        double tick = unit * (target/unit <= 1.32 ? 1 : target/unit <= 3.15 ? 2 : target/unit <= 6.7 ? 5 : 10);
        return new(Math.Floor(lo/tick)*tick, Math.Ceiling(hi/tick)*tick, tick, any);
    }

    internal static double? PixelY(PlotSpec spec, double height, double value)
    {
        var domain = Scale(spec);
        if (!domain.HasData || height <= Top+Footer || !double.IsFinite(value) || value < domain.Min || value > domain.Max) return null;
        return domain.Map(height,value);
    }

    // Uniform-x monotone Hermite tangents. Plateaux stay flat and missing dates split runs.
    sealed class Curve
    {
        public readonly double[] Y, M;
        public Curve(double[] y)
        {
            Y=y; M=new double[y.Length];
            for (int i=0; i<y.Length; i++)
            {
                if (!Valid(i)) continue;
                bool left = i>0 && Valid(i-1), right = i+1<y.Length && Valid(i+1);
                double a = left ? y[i]-y[i-1] : 0, b = right ? y[i+1]-y[i] : 0;
                M[i] = !left ? b : !right ? a : a*b<=0 ? 0 : 2*a*b/(a+b);
            }
        }
        public bool Valid(int i) => double.IsFinite(Y[i]);
        public static void KeepOrdered(Curve upper, Curve lower)
        {
            // Bound the separation of corresponding Bezier controls, too.
            for (int i=0; i<upper.Y.Length; i++)
            {
                if (!upper.Valid(i) || !lower.Valid(i)) continue;
                double bound=3*Math.Max(0,lower.Y[i]-upper.Y[i]);
                double delta=Math.Abs(upper.M[i]-lower.M[i]);
                if (delta<=bound) continue;
                upper.M[i]*=bound/delta; lower.M[i]*=bound/delta;
            }
        }
        public double At(int i,double t)
        {
            double u=1-t;
            return Y[i]*u*u*(1+2*t) + Y[i+1]*t*t*(1+2*u) + M[i]*t*u*u - M[i+1]*t*t*u;
        }
    }

    static Color Rgb(int rgb,byte a=255) => Color.FromArgb(a,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
    static SolidColorBrush Ink(int rgb,byte a=255) => new(Rgb(rgb,a));
    static LinearGradientBrush Fade(int rgb,byte strength) => new() {
        StartPoint=new Point(0,0), EndPoint=new Point(0,1), GradientStops={
            new GradientStop { Color=Rgb(rgb,strength),Offset=0 },
            new GradientStop { Color=Rgb(rgb,7),Offset=1 }
        }
    };

    internal static void Draw(Canvas canvas,double width,double height,PlotSpec spec,HighContrastPalette? palette)
    {
        canvas.Children.Clear();
        var data=spec.Dots;
        int count=data.Length;
        bool small=width<600, light=spec.Light, temp=spec.Metric==0, rain=spec.Metric==1;
        double left=Left(spec.Metric,small), right=width-Right, baseline=height-Footer;
        if (count==0 || baseline<=Top || right<=left) return;
        var domain=Scale(spec);
        double stride=(right-left)/Math.Max(1,count-1);
        double X(int i) => left+stride*i;
        double Y(double value) => domain.Map(height,value);
        var foreground=palette?.Text??Ink(light?0x142539:0xF8FBFF);
        var muted=palette?.Text??Ink(light?0x43556C:0xBFCADE);
        var grid=palette?.Disabled??Ink(light?0x2E4265:0xFAFBFF,light?(byte)69:(byte)119);
        var average=palette?.Text??Ink(light?0x27304E:0xFFFFFF,237);
        int upperColor=spec.Metric switch {
            0 => light?0xC8361C:0xF03025, 1 => light?0x146AB7:0x4FA6FF,
            2 => light?0x007469:0x85FCE1, _ => light?0x1764A2:0x84DFFF
        };
        var upperBrush=palette?.Text??Ink(upperColor);
        var lowerBrush=palette?.Link??Ink(light?0x0968DA:0x1677FF);
        void Put(FrameworkElement el,double x=0,double y=0)
        {
            el.IsHitTestVisible=false;
            Canvas.SetLeft(el,x); Canvas.SetTop(el,y); canvas.Children.Add(el);
        }
        TextBlock Text(string label,Brush brush,double size,bool bold=false) => new() {
            Text=label,FontSize=size,Foreground=brush,TextAlignment=TextAlignment.Center,
            FontWeight=bold?Microsoft.UI.Text.FontWeights.Bold:Microsoft.UI.Text.FontWeights.SemiBold,
            IsTextScaleFactorEnabled=false
        };
        void Label(string label,double cx,double cy,double w,Brush brush,double size,bool bold=false)
        {
            var text=Text(label,brush,size,bold);
            text.Width=w;
            Put(text,Math.Clamp(cx-w/2,0,Math.Max(0,width-w)),cy-size*.69);
        }
        void Rule(double x1,double y1,double x2,double y2,Brush brush,double thickness=1) =>
            Put(new Line{ X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=brush,StrokeThickness=thickness });
        void Paint(PathGeometry path,Brush? fill,Brush? stroke=null,double weight=1,bool dotted=false)
        {
            if (path.Figures.Count==0) return;
            var shape=new VectorPath {
                Data=path, Width=width, Height=height, Stretch=Stretch.None, Fill=fill, Stroke=stroke,
                StrokeThickness=weight, StrokeLineJoin=PenLineJoin.Round
            };
            if (dotted) { shape.StrokeDashArray=new DoubleCollection{1.2,1.85}; shape.StrokeDashCap=PenLineCap.Flat; }
            Put(shape);
        }
        Curve Series(Func<Dot,double?> pick,bool enabled,bool observed=false)
        {
            var y=new double[count];
            for (int i=0; i<count; i++)
            {
                var d=data[i];
                y[i]=enabled && (!observed||!d.Future||spec.Future) && pick(d) is double v && double.IsFinite(v) ? Y(v) : double.NaN;
            }
            return new Curve(y);
        }
        var upper=Series(d=>d.Upper,spec.High,true);
        var lower=Series(d=>d.Lower,spec.Low,true);
        var normUpper=Series(d=>d.AvgUpper,spec.Normal);
        var normLower=Series(d=>d.AvgLower,spec.Normal);
        var p90=Series(d=>d.P90,spec.Band);
        var p10=Series(d=>d.P10,spec.Band);
        Curve.KeepOrdered(upper,lower);
        Curve.KeepOrdered(normUpper,normLower);
        Curve.KeepOrdered(p90,p10);

        IEnumerable<(int Start,int End)> Runs(Curve a,Curve? b=null)
        {
            int i=0;
            bool Present(int j)=>a.Valid(j) && (b==null||b.Valid(j));
            while (i<count)
            {
                if (!Present(i)) {i++;continue;}
                int first=i;
                while (i+1<count && Present(i+1)) i++;
                yield return (first,i++);
            }
        }
        void Follow(PathFigure figure,Curve c,int start,int end)
        {
            int direction=end>=start?1:-1;
            double dx=stride*direction/3;
            for (int i=start; i!=end; i+=direction)
            {
                int next=i+direction;
                figure.Segments.Add(new BezierSegment{
                    Point1=new Point(X(i)+dx,c.Y[i]+direction*c.M[i]/3),
                    Point2=new Point(X(next)-dx,c.Y[next]-direction*c.M[next]/3),
                    Point3=new Point(X(next),c.Y[next])
                });
            }
        }
        void Fill(Curve a,Curve? b,Brush brush)
        {
            var geometry=new PathGeometry();
            foreach (var (start,end) in Runs(a,b))
            {
                if (start==end) continue;
                var figure=new PathFigure{ StartPoint=new Point(X(start),a.Y[start]), IsClosed=true };
                Follow(figure,a,start,end);
                figure.Segments.Add(new LineSegment{Point=new Point(X(end),b?.Y[end]??baseline)});
                if (b==null) figure.Segments.Add(new LineSegment{Point=new Point(X(start),baseline)});
                else Follow(figure,b,end,start);
                geometry.Figures.Add(figure);
            }
            Paint(geometry,brush);
        }
        void Stroke(Curve curve,Brush brush,bool historical=false)
        {
            var solid=new PathGeometry();var forecast=new PathGeometry();
            foreach (var (start,end) in Runs(curve))
            {
                if (start==end)
                {
                    Put(new Ellipse{Width=3,Height=3,Fill=brush},X(start)-1.5,curve.Y[start]-1.5);
                    continue;
                }
                int i=start;
                while (i<end)
                {
                    bool dashed=!historical && data[i+1].Future;
                    int j=i+1;
                    while (j<end && (historical||data[j+1].Future==dashed)) j++;
                    var f=new PathFigure{StartPoint=new Point(X(i),curve.Y[i])};
                    Follow(f,curve,i,j);
                    (dashed?forecast:solid).Figures.Add(f);i=j;
                }
            }
            Paint(solid,null,brush,palette!=null?2:historical?1.33:spec.Yearly?1.09:1.28,historical);
            Paint(forecast,null,brush,1.62,true);
        }
        void Bars()
        {
            var past=new PathGeometry();var future=new PathGeometry();
            double bar=Math.Min(18,Math.Max(.85,stride*.62));
            for (int i=0; i<count; i++)
            {
                if (!upper.Valid(i)||upper.Y[i]>=baseline) continue;
                double x=Math.Clamp(X(i),left+bar/2,right-bar/2);
                var f=new PathFigure{ StartPoint=new Point(x,baseline) };
                f.Segments.Add(new LineSegment{Point=new Point(x,upper.Y[i])});
                (data[i].Future?future:past).Figures.Add(f);
            }
            Paint(past,null,upperBrush,bar);
            Paint(future,null,palette?.Link??Ink(upperColor,153),bar);
        }
        void PrecipitationDeficit()
        {
            // Shade only where the plotted cumulative precipitation is below its normal.
            var geometry=new PathGeometry();
            int steps=spec.Yearly?2:10;
            foreach (var (start,end) in Runs(upper,normUpper))
            {
                if (start==end) continue;
                var f=new PathFigure{StartPoint=new Point(X(start),normUpper.Y[start]),IsClosed=true};
                Follow(f,normUpper,start,end);
                for (int i=end-1; i>=start; i--)
                for (int j=steps; j>=0; j--)
                {
                    double t=(double)j/steps;
                    f.Segments.Add(new LineSegment{Point=new Point(X(i)+stride*t,Math.Max(upper.At(i,t),normUpper.At(i,t)))});
                }
                geometry.Figures.Add(f);
            }
            Paint(geometry,Ink(0xF4A760,light?(byte)80:(byte)69));
        }
        if (palette != null)
        {
            if (spec.Band)
            {
                Stroke(p90,palette.Disabled,true);
                Stroke(p10,palette.Disabled,true);
            }
        }
        else if (spec.Band) Fill(p90,p10,Ink(light?0x627B97:0xE8EEFB,light?(byte)56:(byte)99));
        if (palette==null && temp)
        {
            Fill(upper,spec.Low?lower:null,Fade(light?0xF37B42:0xDD311C,light?(byte)79:(byte)81));
            Fill(lower,null,Fade(light?0x318AFA:0x437EED,91));
        }
        else if (palette==null && (!rain||spec.Cumulative))
        {
            int tint=spec.Metric switch { 1=>0x4172EF,2=>light?0x1CACA1:0x8BF1DB,_=>light?0x268FEA:0x8EC8FF };
            Fill(upper,null,Fade(tint,light?(byte)80:(byte)112));
            if (rain && spec.Normal) PrecipitationDeficit();
        }

        double font=small?11:13;
        int rows=(int)Math.Round((domain.Max-domain.Min)/domain.Tick);
        for(int n=0;n<=rows;n++)
        {
            double value=domain.Min+n*domain.Tick, y=Y(value);
            Rule(left,y,right,y,grid,palette==null?.88:.55);
            string number=Math.Round(value,4).ToString("0.####");
            if (temp || spec.Metric==2) Label(number+(temp?"°":"%"),left*.52,y,left-3,foreground,font);
            else
            {
                string unit=spec.Unit switch{ "mm"=>"毫米", "cm"=>"厘米", "km/h" when !small=>"公里/小时", _=>spec.Unit };
                Label(number,left*.52,y-font*.55,left-2,foreground,font);
                Label(unit,left*.52,y+font*.55,left-2,foreground,font);
            }
        }
        if (rain&&!spec.Cumulative) Bars(); else Stroke(upper,upperBrush);
        Stroke(lower,lowerBrush);
        Stroke(normUpper,average,true);
        Stroke(normLower,average,true);

        if (spec.Yearly)
        {
            int gap=(right-left)<470?2:1;
            int firstFull=Array.FindIndex(data,d=>d.Date.Day==1);
            if(firstFull<0)firstFull=0;
            int m=0;double previous=-100;
            for(int i=0;i<count;i++)
            {
                var d=data[i].Date;
                if (i!=0 && data[i-1].Date.Month==d.Month) continue;
                double x=X(i);
                Rule(x,baseline,x,baseline+7,grid);
                if(i<firstFull)continue;
                bool active=d.Month==spec.Today.Month&&d.Year==spec.Today.Year;
                double center=Math.Clamp(x,24,width-24);
                if(m++%gap!=0 || center-previous < (small?33:45)) continue;
                string label=small?d.Month+"月":MonthNames[d.Month-1];
                Label(label,center,baseline+18,48,active?foreground:muted,font,active);
                previous=center;
            }
            var badge=Text(data[firstFull].Date.Year.ToString(),palette?.SelectedText??Ink(light?0xF0F7FF:0x1C263E),10);
            Put(new Border{Child=badge,Background=palette?.Selection??Ink(light?0x5A718E:0xACB6CD,221),CornerRadius=new(2),Width=35,Height=14},X(firstFull),baseline-15);
        }
        else
        {
            bool showDirection=spec.Metric==3 && data.Any(d=>!string.IsNullOrEmpty(d.Direction));
            int step=Math.Max(1,(int)Math.Ceiling((showDirection?(small?42:52):(small?23:26))/stride));
            for(int i=0; i<count; i+=step)
            {
                var d=data[i].Date;double x=X(i);
                Rule(x,baseline,x,baseline+(showDirection?4:7),grid);
                if(showDirection&&(!data[i].Future||spec.Future)&&data[i].Direction is {Length:>0} heading)
                    Label(heading,x,baseline+10,small?39:50,muted,font-1);
                Label(d.Day.ToString(),x,baseline+(showDirection?26:18),24,d==spec.Today?foreground:muted,font,d==spec.Today);
            }
        }
        int today=Array.FindIndex(data,d=>d.Date==spec.Today);
        if (today>=0)
        {
            double x=X(today);
            Rule(x,0,x,baseline,palette?.Text??Ink(light?0x132C49:0xF5FAFF,155));
            var text=Text("预报起",palette?.SelectedText??Ink(0xFFFFFF),12,true);
            text.VerticalAlignment=VerticalAlignment.Center;
            Put(new Border{Width=52,Height=20,CornerRadius=new(10),Background=palette?.Selection??Ink(0x2E3138),Child=text},Math.Clamp(x-26,left,right-52),5);
        }
        if (!domain.HasData) Label("当前选择没有可显示的数据",(left+right)/2,(Top+baseline)/2,208,muted,14);
    }
}
