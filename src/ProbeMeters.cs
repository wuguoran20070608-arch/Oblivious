#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.Graphics.Canvas;
using System.Diagnostics;
using System.Net.Http;
using Oblivious.Core;

namespace Oblivious;
public sealed partial class MainWindow
{
    private async Task AuditMeters(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _timer.Stop();
        _vm.Prefs.Quality=MotionQuality.Still;
        Theme34(true);
        await Size34(resize,1160,760);
        using var client=new HttpClient(new OfflineLink());
        _feeds=new Feeds(_vm.Storage,client);
        await LoadAir();
        await Route34(3);
        Ensure34(_tiles.Count==12 && _tiles[7].Image.Source!=null,"meters from local fixtures");
        var initial=_tiles.Select(t=>t.Image.Source).ToArray();
        _detailDrawn=null;
        DrawDetails();
        int reused=_tiles.Where((t,i)=>t.Image.Source!=null && ReferenceEquals(t.Image.Source,initial[i])).Count();
        var samples=new double[20];
        var before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<samples.Length;i++){
            long t=Stopwatch.GetTimestamp();
            _detailDrawn=null;
            DrawDetails();
            samples[i]=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        }
        var bytes=(GC.GetAllocatedBytesForCurrentThread()-before)/samples.Length;
        Array.Sort(samples);
        Probe.Write(FormattableString.Invariant($"METERS draws={samples.Length} reused={reused} median_ms={samples[10]:F3} p95_ms={samples[18]:F3} bytes/op={bytes}"));
        Ensure34(reused==12,"same-device redraw reuses twelve drawing surfaces");
        await shot("meters-dark",DetailSection);
        _vm.Prefs.Fahrenheit=true;
        Theme34(false);
        await shot("meters-light",DetailSection);
        Contrast=true;Repaint();
        await shot("meters-hc-branch",DetailSection);
        Ensure34(_tiles.All(t=>t.Image.Source!=null),"every drawing survives theme changes");
        using var target = new CanvasRenderTarget(CanvasDevice.GetSharedDevice(), 300, 210, 96);
        int Area(int id, double value)
        {
            using (var ds=target.CreateDrawingSession())
            {
                ds.Clear(Microsoft.UI.Colors.Transparent);
                PaintMeter(ds,id,_vm.Report!,value,[],default);
            }
            var pixels = target.GetPixelBytes();
            if (pixels[(105*300+150)*4+3] != 0) throw new InvalidOperationException("Meter label covered");
            int count=0;
            for (int i=3;i<pixels.Length;i+=4) if(pixels[i]>127)count++;
            return count;
        }
        foreach(int id in new[]{2,3})
        {
            double limit = id==2 ? 100 : 25;
            int zero=Area(id,0), half=Area(id,limit/2), full=Area(id,limit);
            Ensure34(zero>0 && zero<half && half<full && full==Area(id,limit*2),
                $"contrast level {id}, clear label, pixels {zero} / {half} / {full}");
        }
        Probe.Write($"PASS {_checks34} meters");
    }
}
#endif
