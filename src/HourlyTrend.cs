using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.Numerics;
using Windows.Foundation;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;
using Microsoft.UI.Xaml;

namespace Oblivious;

public sealed partial class MainWindow
{
    // Each contiguous run gets its own curve. A monotone harmonic tangent avoids spurious peaks.
    private IEnumerable<(Point A, Point B, Point End)> Segments(double[] y, int start, int last)
    {
        double Slope(int i)
        {
            if (i == start || i == last) return 0;
            double a = y[i]-y[i-1], b = y[i+1]-y[i];
            return a*b <= 0 ? 0 : 2*a*b/(a+b);
        }
        for (int i=start;i<last;i++)
        {
            double u = _axis.Center(i), v = _axis.Center(i+1), dx = (v-u)/3;
            yield return (new Point(u+dx,y[i]+Slope(i)/3),new Point(v-dx,y[i+1]-Slope(i+1)/3),new Point(v,y[i+1]));
        }
    }

    private CanvasImageSource? _hourFill;
    private (float Width, float Height, float Dpi) _fillSize;
    private readonly record struct TrendRun(int First, int Last, double Left, double Right);

    private void DrawTrend(double[] y, bool area)
    {
        var runs = new List<TrendRun>();
        for (int i = 0; i < y.Length;)
        {
            if (!double.IsFinite(y[i])) { i++; continue; }
            int start = i;
            while (i+1 < y.Length && double.IsFinite(y[i+1])) i++;
            int last = i++;
            if (start == last)
            {
                Plot(Curve,Circle(6,Contrast ? NormalInk : Ink(area ? MetricColor(_metric,_values[start]) : LineInk)),
                    _axis.Center(start)-3,y[start]-3);
                continue;
            }
            double left = start == 0 ? _axis.Left : _axis.Center(start);
            double right = last == y.Length-1 ? _axis.Left+_axis.Width : _axis.Center(last);
            runs.Add(new(start, last, left, right));
        }
        if (runs.Count == 0 || (area && !Contrast && TryArea(y, runs))) return;
        foreach (var (start, last, left, right) in runs)
        {
            // A native path also works without a GPU or in Windows contrast themes.
            var (geo,path)=BeginPath(new Point(left,y[start]));
            path.Segments.Add(new LineSegment{Point=new Point(_axis.Center(start),y[start])});
            foreach (var segment in Segments(y,start,last))
                path.Segments.Add(new BezierSegment{Point1=segment.A,Point2=segment.B,Point3=segment.End});
            path.Segments.Add(new LineSegment{Point=new Point(right,y[last])});
            var stroke=Stroke(geo,Contrast ? NormalInk : Ink(area ? MetricColor(_metric,_values[start]) : LineInk),
                area ? 2.5 : 2);
            if (Contrast && !area) stroke.StrokeDashArray=new DoubleCollection{5,3};
            Curve.Children.Add(stroke);
            if (area && !Contrast)
            {
                path.Segments.Add(new LineSegment{Point=new Point(right,_graphBase)});
                path.Segments.Add(new LineSegment{Point=new Point(left,_graphBase)});
                path.IsClosed = true;
                stroke.Stroke = null;
                var color=MetricColor(_metric,_values[start]);
                Curve.Children.Add(new ShapePath{Data=geo,Fill=Gradient(Tint(color,178),Tint(color,8),true)});
            }
        }
    }

    // Win2D only rasterises the translucent fill. All labels and hit targets are native WinUI.
    private bool TryArea(double[] y, List<TrendRun> runs)
    {
        try
        {
            var device = AcquireWeatherDevice();
            float width = (float)_chartWidth, height = (float)(_graphBase+1);
            float dpi = DisplayMetrics.DrawingDpi(Root.XamlRoot);
            // Clear once for all runs. Each run still has its own path and gradient,
            // so no pixels from the previous forecast survive in a missing interval.
            if (_hourFill == null || _hourFill.Device != device || _fillSize != (width, height, dpi))
            {
                _hourFill = new CanvasImageSource(device, width, height, dpi);
                _fillSize = (width, height, dpi);
            }
            using (var session = _hourFill.CreateDrawingSession(Microsoft.UI.Colors.Transparent))
            foreach (var (start, last, left, right) in runs)
            {
                using var path = new CanvasPathBuilder(device);
                static Vector2 V(Point p)=>new((float)p.X,(float)p.Y);
                path.BeginFigure((float)left,(float)y[start]);
                path.AddLine((float)_axis.Center(start),(float)y[start]);
                foreach (var seg in Segments(y,start,last)) path.AddCubicBezier(V(seg.A),V(seg.B),V(seg.End));
                path.AddLine((float)right,(float)y[last]);
                path.AddLine((float)right,(float)_graphBase);
                path.AddLine((float)left,(float)_graphBase);
                path.EndFigure(CanvasFigureLoop.Closed);
                using var geometry = CanvasGeometry.CreatePath(path);
                var stops = new CanvasGradientStop[last-start+1];
                float top = (float)y[start];
                for (int i=start; i<=last; i++)
                {
                    top = Math.Min(top, (float)y[i]);
                    stops[i-start] = new CanvasGradientStop {
                        Position = (float)((_axis.Center(i)-left)/(right-left)),
                        Color = Tint(MetricColor(_metric,_values[i]))
                    };
                }
                using var hue = new CanvasLinearGradientBrush(device,stops) {
                    StartPoint=new((float)left,0), EndPoint=new((float)right,0)
                };
                using var fade = new CanvasLinearGradientBrush(device,Tint(0xFFFFFF,Dark?(byte)175:(byte)215),Tint(0xFFFFFF,4)) {
                    StartPoint=new(0,top), EndPoint=new(0,(float)Math.Max(top+1,_graphBase))
                };
                // The monotone curve stays within the sample envelope. Leave a DIP
                // around its bounds for antialiasing, including fractional scales.
                var clip = new Rect(left-1,top-1,right-left+2,_graphBase-top+2);
                using (runs.Count == 1 ? session.CreateLayer(fade) : session.CreateLayer(fade,clip))
                    session.FillGeometry(geometry,hue);
            }
            Plot(Curve,new Image{Source=_hourFill,Width=width,Height=height,Stretch=Stretch.Fill},0,0);
            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException)
        {
            WeatherGraphics.ReportLoss(_weatherDevice, ex);
            _hourFill = null;
            return false;
        }
    }
}
