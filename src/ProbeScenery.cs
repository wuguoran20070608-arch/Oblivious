#if VERIFY
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using Windows.Graphics.Imaging;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async Task Proof32(string suite,Action<int,int> resize)
    {
        var list=(Environment.GetEnvironmentVariable("OB_CHECK_CODES")??"").Split(',',StringSplitOptions.RemoveEmptyEntries);
        var places=list.Length!=0?list.Select(id=>PlaceIndex.All.Single(e=>e.Code==id)).ToArray():
            PlaceIndex.All.OrderBy(p=>p.Code).ToArray();
        var keys=(Environment.GetEnvironmentVariable("OB_CHECK_WEATHER")??"").Split(',',StringSplitOptions.RemoveEmptyEntries);
        var cases=keys.Length==0?Scenes.Select(s=>s.Key).ToArray():keys;
        bool metricsOnly = suite is ("quality32" or "lights32" or "dawn32") &&
            Environment.GetEnvironmentVariable("OB_SUMMARY32")=="1";
        if (metricsOnly) Probe.Write("Metrics mode: validate each rendered composite, keep tables and diagnostic masks, skip frame JPEGs");
        int total=0, errors=0;
        PixelAudit.Enabled=suite is "quality32" or "lights32" or "dawn32" ||
            suite=="proof" && Environment.GetEnvironmentVariable("OB_PIXEL32")=="1";
        if(PixelAudit.Enabled)PixelAudit.Open();
        _vm.Prefs.AutoRefresh=false;
        _vm.Prefs.ShowPerson=true;
        _vm.Prefs.Quality=MotionQuality.Still;
        var report=Path.Combine(Probe.Dir,"frames.csv");
        File.WriteAllText(report,"code,weather,layout,width,height,person,x,y,height_px,stars,water,emit,reflect,outside,checksum,ms\n");
        var timer=Stopwatch.StartNew();
        async Task Ready(PlaceEntry place,string key)
        {
            if(_outOfView || Scroller.VerticalOffset>1)
            {
                Probe.Write($"Restore sample viewport {place.Code}/{key} y={Scroller.VerticalOffset:F0}");
                Scroller.ChangeView(null,0,null,true);
                Root.UpdateLayout();
                CheckViewport();
            }
            for(int k=0;k<300 && (_isDecoding || _committed.Key!=key || _committed.Landscape?.Code!=place.Code ||
                _atmosphere.Blend.InFlight || _zooming);k++)await Task.Delay(20);
            if(_isDecoding || _committed.Key!=key || _committed.Landscape?.Code!=place.Code ||
                _atmosphere.Blend.InFlight || _zooming || _committed.Surface==null || _atmosphere.Error!=null ||
                _photos.Count(p=>p.ImageSource!=null)!=1)
                throw new InvalidOperationException($"Ill-formed scene {place.Code} {key} {SkyStatusLabel.Text} map={_committed.Surface!=null} {_atmosphere.Error}");
        }
        async Task<uint> Capture(string name,bool png=false)
        {
            // XAML changes brush immediately even if the visitor has scrolled the
            // animation out of view. Don't record a stopped foreground over a new photo.
            if(_outOfView || Scroller.VerticalOffset>1)
            {
                Scroller.ChangeView(null,0,null,true);
                await Task.Delay(35);
                Root.UpdateLayout();
            }
            CheckViewport();
            if(_minimized || _outOfView)throw new InvalidOperationException($"Capture unavailable {name} minimized={_minimized} away={_outOfView}");
            int before=_atmosphere.Frames;
            _atmosphere.Redraw();
            if(before==_atmosphere.Frames)throw new InvalidOperationException($"No fresh overlay {name} {_atmosphere.Error}");
            await Task.Delay(34);
            if(_minimized || _outOfView)throw new InvalidOperationException($"Suspended during capture {name}");
            var frame=await PixelAudit.Read(Hero);
            var pixels=frame.Data;
            if(pixels.Length<40000)throw new Exception("Empty composite");
            uint hash=2166136261;
            int min=255,max=0;
            for(int i=20;i<pixels.Length;i+=1012)
            {
                hash=unchecked((hash^pixels[i])*16777619);
                min=Math.Min(min,pixels[i]);max=Math.Max(max,pixels[i]);
            }
            if(max-min<50)throw new Exception("Blank exposure "+name);
            if (metricsOnly && !png) return hash;
            using var file=File.Create(Path.Combine(Probe.Dir,name+(png?".png":".jpg")));
            using var random=file.AsRandomAccessStream();
            var writer=await BitmapEncoder.CreateAsync(png?BitmapEncoder.PngEncoderId:BitmapEncoder.JpegEncoderId,random);
            // While a compositor clip is active the visual occupies only the
            // exposed rows of the full layout. The rest is transparent padding.
            int shown=suite=="motion32" && _zooming
                ? Math.Clamp((int)Math.Round(_exposed),1,frame.Height):frame.Height;
            if(shown!=frame.Height)Array.Resize(ref pixels,frame.Width*shown*4);
            writer.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore,(uint)frame.Width,(uint)shown,96,96,pixels);
            await writer.FlushAsync();
            return hash;
        }
        async Task ResizeCamera(int w,int h,bool expand)
        {
            resize(w,h);
            await Task.Delay(145);
            if(_expanded!=expand)ToggleExpansion();
            await Task.Delay(175);
            if(suite=="proof" && w==1180 && h==696 && !expand)
            {
                // Native border measurements differ by half a DIP at some scales.
                Hero.Height=235;
                await Task.Delay(42);
            }
            Root.UpdateLayout(); ArrangeBackdrop();PlaceTraveler();_atmosphere.Redraw();
        }
        SetPreview("day");
        if(suite is "quality32" or "switch32" or "reel32" or "lights32" or "dawn32")
        {
            await ResizeCamera(1180,758,true);
            if(suite=="quality32")await Quality32(places,cases,Ready,Capture);
            if(suite=="switch32")await Switch32(places,Ready,Capture);
            if(suite=="reel32")await Reel32(places,Ready);
            if(suite=="lights32")await Lights32(places,Ready,Capture);
            if(suite=="dawn32")await Dawn32(places,Ready,Capture);
            return;
        }
        if(suite=="camera32")
        {
            await Camera32(places,Ready,Capture,ResizeCamera);
            return;
        }
        if(suite=="motion32")
        {
            await Motion32(places,Ready,Capture,ResizeCamera);
            return;
        }
        var layouts=new[]{("banner",1180,696,false),("full",1180,758,true),("slim",500,800,false)};
        foreach(var (layout,width,height,expand) in layouts)
        {
            await ResizeCamera(width,height,expand);
            foreach(var place in places)
            {
                _samplePlace=place.City;
                var seen=new HashSet<uint>();
                foreach(var key in cases)
                {
                    long start=Stopwatch.GetTimestamp();
                    SetPreview(key);
                    await Ready(place,key);
                    Root.UpdateLayout();ArrangeBackdrop();PlaceTraveler();_atmosphere.Redraw();
                    uint hash=await Capture(place.Code+"-"+key+"-"+layout,false);
                    var terrain=_committed.Surface!;
                    var m=_atmosphere.Measurements;
                    var stage=Stage.Layout((float)Hero.ActualWidth,(float)Hero.ActualHeight,_committed,
                        _atmosphere.ClearWidth,_atmosphere.HeaderHeight);
                    int invalid=m.Escapes+terrain.Escapes;
                    bool expected=stage.PersonHeight>0;
                    if(m.People!=(expected?1:0) || expected &&
                        (TravelerTarget.Visibility!=Visibility.Visible || Math.Abs(Canvas.GetLeft(TravelerTarget)+TravelerTarget.Width*.5-stage.FootX)>.5))invalid++;
                    if(m.Stars>0 && key is not ("night" or "cloudnight"))invalid++;
                    if((m.Ripples>0 || terrain.ReflectionPixels>0) && !terrain.HasWater)invalid++;
                    if(!seen.Add(hash))invalid++;
                    if(PixelAudit.Enabled)
                        invalid+=await AuditVisible(place,key,layout,terrain,expected,m.Stars,m.Ripples);
                    if(invalid>0)
                    {
                        Probe.Write($"FAIL {place.Code} {key} {layout} escaped={invalid} size={stage.PersonHeight} people={m.People} stars={m.Stars}");
                        errors++;
                    }
                    var row=FormattableString.Invariant($"{place.Code},{key},{layout},{Hero.ActualWidth},{Hero.ActualHeight},{m.People},{stage.FootX:F1},{stage.FootY:F1},{stage.PersonHeight:F1},{m.Stars},{m.Ripples},{terrain.EmitterPixels},{terrain.ReflectionPixels},{invalid},{hash:X8},{Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0}");
                    File.AppendAllText(report,row+"\n");
                    total++;
                }
                if(total%100==0 || places.Length<12)Probe.Write($"tested {total} {layout} {place.Code} elapsed={timer.Elapsed.TotalSeconds:F2}");
            }
        }
        if(errors!=0 || _atmosphere.DrawErrors!=0)throw new Exception($"FAIL proof {errors} composites, {_atmosphere.DrawErrors} draw errors");
        Probe.Write($"PASS proof {total} composites, {places.Length} scenes, {timer.Elapsed.TotalSeconds:F1}s");
    }
}
#endif
