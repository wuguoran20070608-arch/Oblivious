#if VERIFY
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async Task Reel32(PlaceEntry[] places,Func<PlaceEntry,string,Task> ready)
    {
        const int fps=24,seconds=12;
        _vm.Prefs.Ambient=false;
        _vm.Prefs.AutoRefresh=false;
        using var output=new StreamWriter(Path.Combine(Probe.Dir,"films.csv"));
        output.WriteLine("code,width,height,fps,frames,elapsed_s,max_late_ms,draws,distinct_samples,errors");
        int total=0;
        foreach(var place in places)
        {
            _vm.Prefs.Quality=MotionQuality.Still;
            _samplePlace=place.City;
            SetPreview("day");
            if(_expanded)ToggleExpansion();
            await ready(place,"day");
            await Task.Delay(225);
            Scroller.ChangeView(null,0,null,true);
            Root.UpdateLayout();
            var shot=new RenderTargetBitmap();
            double scale=Root.XamlRoot.RasterizationScale;
            int requestW=(int)(Root.ActualWidth/scale),requestH=(int)(Root.ActualHeight/scale);
            await shot.RenderAsync(Root,requestW,requestH);
            int w=shot.PixelWidth,h=shot.PixelHeight;
            if(w<1000 || h<680 || w%2!=0 || h%2!=0)throw new InvalidDataException($"Invalid reel size {w}x{h}");
            var movie=new InspectionMovie(Path.Combine(Probe.Dir,place.Code+".mp4"),w,h,fps,seconds*fps);
            _vm.Prefs.Quality=MotionQuality.Standard;
            AnimateScene();
            await Task.Delay(460);
            if(!_atmosphere.Running)throw new InvalidDataException("Animation unavailable");
            var watch=Stopwatch.StartNew();
            int first=_atmosphere.Frames;
            double late=0;
            var stamps=new HashSet<uint>();
            for(int k=0;k<seconds*fps;k++)
            {
                double due=k*1000d/fps;
                double wait=due-watch.Elapsed.TotalMilliseconds;
                if(wait>0)await Task.Delay(TimeSpan.FromMilliseconds(wait));
                if(k==18 || k==261)ToggleExpansion();
                if(k==30)SpeedSlider.Value=34;
                if(k==66)SetPreview("rain");
                if(k==148)SetPreview("dusk");
                if(k==195)SetPreview("night");
                late=Math.Max(late,watch.Elapsed.TotalMilliseconds-due);
                await shot.RenderAsync(Root,requestW,requestH);
                byte[] bgra=(await shot.GetPixelsAsync()).ToArray();
                if(k%(fps/2)==0)
                {
                    uint hash=2166136261;
                    for(int y=85;y<275;y+=3)
                    for(int x=360;x<w-85;x+=4)
                        hash=unchecked((hash^bgra[(y*w+x)*4+1])*16777619);
                    stamps.Add(hash);
                }
                if(_atmosphere.Measurements.Escapes>0 || _atmosphere.DrawErrors>0 ||
                    _outOfView || _minimized || !_atmosphere.Running ||
                    _committed.Landscape?.Code!=place.Code)
                    throw new InvalidDataException($"Frame {place.Code} {k}, {_atmosphere.Error}");
                await movie.Put(bgra);
                total++;
            }
            var elapsed=watch.Elapsed.TotalSeconds;
            await movie.Finish();
            await ready(place,"night");
            if(_expanded || _zooming || stamps.Count<7 || _atmosphere.DrawErrors!=0)
                throw new InvalidDataException($"Incomplete footage {place.Code}");
            var row=FormattableString.Invariant($"{place.Code},{w},{h},{fps},{fps*seconds},{elapsed:F3},{late:F1},{_atmosphere.Frames-first},{stamps.Count},{_atmosphere.DrawErrors}");
            output.WriteLine(row);
            output.Flush();
            Probe.Write("reel "+row);
        }
        Probe.Write($"PASS reel32 {places.Length} MP4, {total} native frames, {_atmosphere.DrawErrors} errors");
    }
}
#endif
