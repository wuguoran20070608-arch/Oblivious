#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

internal static class Probe
{
    public static string Dir => Environment.GetEnvironmentVariable("QING_TEST")!;
    public static bool DisableAnimation {get;set;}
    public static string Log => Path.Combine(Dir,"check.log");
    public static void Write(string s)=>File.AppendAllText(Log,s+"\n");
}
public sealed partial class MainWindow
{
    internal async void VerifyAsync()
    {
        try
        {
            Probe.Write("starting");
            if(Environment.GetEnvironmentVariable("OB_PORTRAIT")=="1"){await PortraitCheck.Run();return;}
            await Task.Delay(1100);
            for(int k=0;k<180&&(Root.ActualWidth<=0||_loading);k++) await Task.Delay(125);
            Probe.Write($"loaded {Root.ActualWidth} {Root.ActualHeight} data {_vm.Report?.City.Label} {Message.Text} {Notice.Title} {_vm.Report?.Time} {_vm.Report?.Code} motion={Motion}");
            if (_vm.Report==null) throw new Exception("No data");
            var scale=Root.XamlRoot.RasterizationScale;
            void Resize(int width,int height) => AppWindow.ResizeClient(new Windows.Graphics.SizeInt32((int)(width*scale),(int)(height*scale)));
            async Task Shot(string name,FrameworkElement? element=null)
            {
                await Task.Delay(560);
                var shot = new RenderTargetBitmap();
                var target = element??Root;
                await shot.RenderAsync(target, (int)(target.ActualWidth/scale),(int)(target.ActualHeight/scale));
                byte[] pixels=(await shot.GetPixelsAsync()).ToArray();
                using var fs=File.Create(Path.Combine(Probe.Dir,name+".png"));
                using var stream=fs.AsRandomAccessStream();
                var writer = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,stream);
                writer.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,
                    (uint)shot.PixelWidth,(uint)shot.PixelHeight,96,96,pixels);
                await writer.FlushAsync();
                Probe.Write($"shot {name} {shot.PixelWidth}x{shot.PixelHeight}, {Week.Children.Count} days, {TimeCells.Children.Count} hours, chart {HourPlot.ActualWidth}×{HourPlot.ActualHeight}, slots {Slots}, scroll {Scroller.ScrollableHeight}, theme {Root.ActualTheme}, scene {_scene}");
            }
            Resize(1180,758);
            Root.RequestedTheme=ElementTheme.Light;
            Root.Background=Ink(0xEDF2F8);
            await Shot("home");
            if(Search.ActualWidth<140 || TimeCells.Children.Count!=Slots || Week.Children.Count!=7)
                throw new InvalidOperationException("Main window layout");
            BuildOptions();BuildPlaces();
            Probe.Write("menus created");
            Probe.Write($"surface ready {_atmosphere.Ready} {_atmosphere.Error} frames {_atmosphere.Frames}");
            if(Environment.GetEnvironmentVariable("OB_SUITES") is {Length:>0} suite)
            {
                if(suite=="type")await ExerciseType(Shot,Resize);
                else await AcceptV3(suite,Shot,Resize);
                return;
            }
            if(Environment.GetEnvironmentVariable("QING_PRESENT") is {Length:>0})
            {
                await ExamineControls(Shot,Resize);
                return;
            }
            if(Environment.GetEnvironmentVariable("QING_INSPECT") is {Length:>0} which)
            {
                await Inspect(which,Shot,Resize);
                return;
            }
            if (Environment.GetEnvironmentVariable("QING_PROFILE") is {Length:>0} test)
            {
                await Profile(test=="full");
                return;
            }
            if(Environment.GetEnvironmentVariable("QING_LAYOUT") is {Length:>0})
            {
                SetPreview("day");
                ToggleExpansion();
                await Task.Delay(2900);
                foreach (int temp in new int[]{30,22,14,5,-5})
                {
                    HeatSlider.Value=temp;
                    await Task.Delay(1900);
                    await Shot("look"+temp,Hero);
                }
                SetPreview("rain");
                await Task.Delay(2400);
                await Shot("umbrella",Hero);
                DirectionSlider.Value=270;SpeedSlider.Value=48;
                await Task.Delay(2130);
                await Shot("raincoat",Hero);
                SetPreview("day");SpeedSlider.Value=29;
                await Task.Delay(3780);
                await Shot("expanded");
                BuildOutfit();
                await Shot("hold",Hero);
                Resize(500,800);
                await Shot("narrow-expanded");
                SetPreview("snow");
                ToggleExpansion();
                await Task.Delay(2590);
                await Shot("narrow-demo");
                SetPreview(null);
                await Task.Delay(2260);
                await Shot("narrow");
                Resize(968,820);
                await Shot("pivot");
                Probe.Write("PASS layout");
                return;
            }
            if(Environment.GetEnvironmentVariable("QING_FAST") is {Length:>0} keyToShow)
            {
                foreach(var scene in keyToShow.Split(','))
                {
                    SetPreview(scene);
                    await Task.Delay(530);
                    await Shot(scene,Hero);
                    Probe.Write($"Frames {_atmosphere.Frames} draw {_atmosphere.CpuDrawMilliseconds} {_atmosphere.Error}");
                }
                return;
            }
            if (Environment.GetEnvironmentVariable("QING_CLIP") is {Length:>0} clip)
            {
                if(clip is "inspection" or "inspect-sample")await InspectMovie(clip=="inspect-sample",Shot);
                else await RecordAsync(scale,clip);
                return;
            }
            foreach(var (key,name) in Scenes)
            {
                SetPreview(key);
                await Task.Delay(2700);
                if(_atmosphere.Blend.Key!=key || DisplayedPhoto is not { PixelWidth:>99 }) throw new Exception("Missing "+key);
                await Shot(key,Hero);
            }
            SetPreview(null);
            await Task.Delay(750);
            Root.RequestedTheme=ElementTheme.Dark;
            Root.Background=Ink(0x19222B);
            _mode=1; ChangePeriod(1);
            await Shot("dark");
            _vm.Prefs.Fahrenheit=true;
            _mode=2;
            Repaint();
            WeatherText();
            Resize(500,824);
            await Shot("slim");
            if(Search.ActualWidth<140 || Grid.GetRow(WeekCard)!=2)
                throw new InvalidOperationException("Compact layout");
            Scroller.ChangeView(null,Scroller.ScrollableHeight,null,true);
            await Shot("below");
            Resize(968,820);
            Scroller.ChangeView(null,0,null,true);
            await Shot("threshold");
            _vm.ToggleStar();DrawStar();
            _vm.ToggleStar();DrawStar();
            Search.Text="上海";
            await SearchAsync("上海",true);
            for (int j=0; j<140 && _loading; j++) await Task.Delay(110);
            if(_vm.Report?.City.Name!="上海") throw new Exception("switch");
            _vm.Prefs.Fahrenheit=false;
            await LoadCityAsync(Wuhan);
            Probe.Write("PASS");
        }
        catch(Exception ex){Probe.Write(ex.ToString());}
        finally {Close();}
    }

    private async Task RecordAsync(double scale,string clip)
    {
        var scenes=new (string key,int temp,int speed,int direction,int seconds)[]{
            ("day",30,0,90,5), ("day",30,12,90,5), ("day",30,34,90,6), ("day",30,34,270,6),
            ("day",22,13,90,4), ("day",14,15,90,4), ("day",5,15,90,4), ("day",-5,21,90,5),
            ("cloud",23,14,90,4), ("overcast",16,24,60,4), ("fog",7,7,260,4),
            ("rain",14,15,90,6), ("rain",14,46,90,5), ("storm",12,44,270,5), ("snow",-5,15,90,6),
            ("dusk",18,13,60,5), ("cloudnight",7,21,0,5), ("night",-6,12,0,6)
        };
        if(clip=="steady") scenes=[("day",22,14,90,64)];
        if(clip=="sample") scenes=[("day",30,25,90,4),("rain",12,18,90,4)];
        bool showcase=clip is "show" or "show-sample";
        if(showcase)scenes=[
            ("home",0,0,0,3),("morning",0,0,0,4),("back",0,0,0,2),
            ("day",30,0,90,6),("day",30,34,90,6),("day",30,34,270,4),("day",30,38,270,6),
            ("day",22,14,90,4),("day",14,15,90,4),("day",5,15,90,4),("day",-5,21,90,4),
            ("cloud",23,14,90,4),("overcast",16,24,60,4),("fog",7,7,260,5),
            ("rain",14,15,90,5),("rain",14,29,90,5),("storm",12,44,270,5),("snow",-5,15,90,12),
            ("dusk",18,13,60,5),("cloudnight",7,21,0,5),("night",-6,12,0,6),("live",0,0,0,4)
        ];
        if(clip=="show-sample")scenes=[..scenes.Take(4),("live",0,0,0,3)];
        _vm.Prefs.AutoRefresh=false;
        _vm.Prefs.Quality=MotionQuality.Standard;
        _vm.Prefs.Ambient=true;
        SoundLabel();
        if(!showcase)ToggleExpansion();
        void Switch(string key,int temp,int speed,int direction)
        {
            if(key=="home")return;
            if(key=="morning"){GoToMorning(DemoStart);return;}
            if(key=="back"){RestoreHour();Scroller.Focus(FocusState.Programmatic);return;}
            if(key=="live"){if(_expanded)ToggleExpansion();return;}
            if(_preview!=key)SetPreview(key);
            _editing=true;
            HeatSlider.Value=temp;SpeedSlider.Value=speed;DirectionSlider.Value=direction;
            _editing=false;
            DialChanged();
        }
        var first=scenes[0];
        Switch(first.key,first.temp,first.speed,first.direction);
        await Task.Delay(showcase?810:3350);
        var bitmap=new RenderTargetBitmap();
        FrameworkElement area=showcase?Root:Hero;
        int width=(int)(area.ActualWidth/scale),height=(int)(area.ActualHeight/scale);
        await bitmap.RenderAsync(area,width,height);
        int outW=bitmap.PixelWidth, outH=bitmap.PixelHeight;
        const int fps=24;
        int speedAt(int original,int tick)=>original is 38 or 29 ? tick>=40 ? 45 : original+(tick/8)%2 : original;
        InspectionMovie? stream=null;
        if(showcase)
        {
            // Use the same local synthesizer with the scheduled inputs. Pre-mix to let the native
            // encoder read ahead, without opening a microphone or capturing any desktop audio.
            var synth=new NatureAudio();
            int total=fps*scenes.Sum(v=>v.seconds);
            int size=NatureAudio.Rate*2/fps;
            byte[] track=new byte[total*size*2];
            var live=SceneWeather.Live(_vm.Report!);
            var weather=live;
            int pos=0;
            foreach(var scene in scenes)
            for(int j=0;j<scene.seconds*fps;j++)
            {
                if(scene.key=="live" && j>=fps)weather=live;
                else if(scene.key is not ("home" or "morning" or "back" or "live"))
                    weather=SceneWeather.Demo(scene.key,scene.temp,speedAt(scene.speed,j),scene.direction);
                synth.Render(System.Runtime.InteropServices.MemoryMarshal.Cast<byte,short>(track.AsSpan(pos*size*2,size*2)),weather,pos<total-7);
                pos++;
            }
            stream=new InspectionMovie(Path.Combine(Probe.Dir,"show.mp4"),outW,outH,fps,total,track);
            Probe.Write($"Show {outW}x{outH}, {total} frames at {fps} fps, local stereo {track.Length} bytes");
        }
        long frames=0;
        using var raw=showcase?null:new FileStream(Path.Combine(Probe.Dir,"panorama.raw"), FileMode.CreateNew,FileAccess.Write,FileShare.Read,131072,FileOptions.Asynchronous|FileOptions.SequentialScan);
        using var audio=showcase?null:new BinaryWriter(File.Create(Path.Combine(Probe.Dir,"ambience.pcm")));
        var mix=new NatureAudio();
        var samples=new short[NatureAudio.Rate*2/fps];
        var hashes=new HashSet<string>();
        var clock=new System.Diagnostics.Stopwatch();
        int n=0;
        foreach(var scene in scenes)
        {
            Switch(scene.key,scene.temp,scene.speed,scene.direction);
            int draws=_atmosphere.Frames;
            var sw=System.Diagnostics.Stopwatch.StartNew();
            clock.Start();
            int count=fps*scene.seconds;
            for(int j=0;j<count;j++)
            {
                if(showcase && scene.key=="day" && scene.speed==0 && j==3*fps)ToggleExpansion();
                if(showcase && (scene.speed is 38 or 29) && j>0 && j<=40 && j%8==0)
                    SpeedSlider.Value=speedAt(scene.speed,j);
                if(scene.key=="live" && j==fps)SetPreview(null);
                await bitmap.RenderAsync(area,width,height);
                if(bitmap.PixelWidth!=outW || bitmap.PixelHeight!=outH)throw new Exception("Recording dimensions changed");
                var pixels=await bitmap.GetPixelsAsync();
                using var buffer=pixels.AsStream();
                if(j%fps==0)
                {
                    var digest=System.Security.Cryptography.SHA256.HashData(buffer);
                    hashes.Add(Convert.ToHexString(digest));
                    buffer.Position=0;
                }
                if(stream!=null)await stream.Put(pixels.ToArray());
                else
                {
                    await buffer.CopyToAsync(raw!,131072);
                    mix.Render(samples,_committed,n<scenes.Length-1 || j<count-7);
                    audio!.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(samples.AsSpan()));
                }
                frames++;
                int delay=(int)(frames*1000/fps-clock.ElapsedMilliseconds);
                if(delay>0) await Task.Delay(delay);
            }
            n++;
            Probe.Write($"{scene} {bitmap.PixelWidth}x{bitmap.PixelHeight} {sw.ElapsedMilliseconds} ms, updates {_atmosphere.Frames-draws}");
        }
        if(stream!=null)await stream.Finish();
        if(_atmosphere.DrawErrors!=0) throw new Exception("Rendering error");
        Probe.Write($"PASS clip {fps} fps {frames} frames, {clock.Elapsed.TotalSeconds:F2}s, unique seconds {hashes.Count}/{frames/fps}");
    }
}
#endif
