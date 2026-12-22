#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;

namespace Oblivious;
public sealed partial class MainWindow
{
    private async Task AuditArea(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _timer.Stop();
        _vm.Prefs.Quality=Core.MotionQuality.Still;
        Contrast=false;
        Theme34(true);
        await Size34(resize,1180,780);
        await Route34(1);
        Ensure34(_mainY.Length==24 && _values.All(double.IsFinite),"24 temperatures");
        var complete=Enumerable.Repeat((_graphBase+_graphTop)/2,24).ToArray();
        var sparse=complete.Select((value,i)=>i%3==2?double.NaN:value).ToArray();
        void Draw(double[] values)
        {
            Curve.Children.Clear();
            DrawTrend(values,true);
        }
        Draw(complete);
        var dense=Curve.Children.OfType<Image>().Single().Source;
        var samples=new double[12];
        int reused=0;
        Draw(sparse);
        var previous=Curve.Children.OfType<Image>().First().Source;
        bool sameAsDense=ReferenceEquals(dense,previous);
        long bytes=0;
        for(int i=0;i<samples.Length;i++){
            long before=GC.GetAllocatedBytesForCurrentThread();
            long start=Stopwatch.GetTimestamp();
            Draw(sparse);
            samples[i]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            bytes+=GC.GetAllocatedBytesForCurrentThread()-before;
            var current=Curve.Children.OfType<Image>().First().Source;
            if(ReferenceEquals(current,previous))reused++;
            previous=current;
            await Task.Yield();
        }
        bytes/=samples.Length;
        int images=Curve.Children.OfType<Image>().Count();
        Array.Sort(samples);
        Probe.Write(FormattableString.Invariant($"AREA runs=8 surfaces={images} reused={reused} median_ms={(samples[5]+samples[6])/2:F3} bytes/op={bytes}"));
        Curve.UpdateLayout();
        await Task.Delay(260);
        var bitmap=new RenderTargetBitmap();
        await bitmap.RenderAsync(Curve);
        var pixels=(await bitmap.GetPixelsAsync()).ToArray();
        Probe.Write($"chart {_chartWidth}, plot {HourPlot.Height}, canvas {Curve.ActualWidth}×{Curve.ActualHeight}, pixels {bitmap.PixelWidth}×{bitmap.PixelHeight}, length {pixels.Length}, x last={_axis.Center(23)} y={_graphBase}");
        await shot("hour-gaps",Curve);
        byte Alpha(int hour,bool middle=false,double depth=.75)
        {
            double position=middle?(_axis.Center(hour)+_axis.Center(hour+1))/2:_axis.Center(hour);
            int x=(int)(position*bitmap.PixelWidth/Curve.ActualWidth);
            // The bitmap can crop empty rows at the bottom. Both axes use the same DPI.
            int y=(int)((_graphTop+(_graphBase-_graphTop)*depth)*bitmap.PixelWidth/Curve.ActualWidth);
            if(x<0 || y<0 || x>=bitmap.PixelWidth || y>=bitmap.PixelHeight)throw new InvalidOperationException($"pixel {x},{y} at {hour}");
            return pixels[(y*bitmap.PixelWidth+x)*4+3];
        }
        Ensure34(Enumerable.Range(0,8).All(i=>Alpha(i*3+2)==0 && Alpha(i*3,true)>0),"transparent gaps and eight separate fills after dense data");
        Ensure34(images==1 && sameAsDense && reused==samples.Length,"one shared hourly surface");
        // Exercise six peaks between gaps. The top bound of each layer is an
        // interior sample, not the beginning of the run.
        var peaks = Enumerable.Range(0,24).Select(i => i % 4 == 3 ? double.NaN :
            _graphTop + (_graphBase-_graphTop)*(i % 4 == 1 ? .1 : .9)).ToArray();
        Draw(peaks);
        Curve.UpdateLayout();
        await Task.Delay(120);
        await bitmap.RenderAsync(Curve);
        pixels=(await bitmap.GetPixelsAsync()).ToArray();
        Ensure34(Enumerable.Range(0,6).All(i=>Alpha(i*4+1,depth:.2)>0 &&
            Alpha(i*4+1,depth:.05)==0 && Alpha(i*4+3)==0),"interior peaks are visible and clip boundaries are transparent");
        Draw(Enumerable.Repeat(double.NaN,24).ToArray());
        Ensure34(Curve.Children.Count==0,"no image for all missing values");
        var isolated=Enumerable.Repeat(double.NaN,24).ToArray();
        isolated[9]=complete[9];
        Draw(isolated);
        Ensure34(Curve.Children.Count==1 && Curve.Children[0] is Microsoft.UI.Xaml.Shapes.Ellipse,"isolated sample remains a dot");
        Contrast=true;
        Draw(sparse);
        Ensure34(Curve.Children.OfType<Microsoft.UI.Xaml.Shapes.Path>().Count()==8,"eight native paths in contrast mode");
        Contrast=false;
        await Size34(resize,710,680);
        DrawHours();
        Ensure34(!ReferenceEquals(previous,Curve.Children.OfType<Image>().First().Source),"new drawing surface after resize");
        Probe.Write($"PASS {_checks34} hourly area checks");
    }
}
#endif
