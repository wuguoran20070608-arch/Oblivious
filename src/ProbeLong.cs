#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using System.Threading.Channels;
using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage.Streams;

namespace Oblivious;

// This streaming recorder only exists in validation builds. No desktop or other window is captured.
// Keep at most five pending BGRA buffers. No multi-gigabyte temporary file for the 10-minute check.
internal sealed class InspectionMovie
{
    private readonly Channel<byte[]> frames=Channel.CreateBounded<byte[]>(new BoundedChannelOptions(5)
        {SingleWriter=true,SingleReader=true});
    private readonly Task encoding;
    private readonly int width,height,count,fps;
    private int next,sound;
    private readonly byte[]? pcm;
    public InspectionMovie(string path,int w,int h,int rate,int length,byte[]? audio=null)
    {
        width=w;height=h;count=length;fps=rate;
        if(w%2!=0 || h%2!=0 || audio!=null && (NatureAudio.Rate%fps!=0 ||
            audio.Length!=NatureAudio.Rate*4/fps*count))throw new ArgumentException("Movie dimensions or timing");
        pcm=audio;
        encoding=Task.Run(async ()=>
        {
            try {await Transcode(path);}
            finally { frames.Writer.TryComplete(); }
        });
    }
    private TimeSpan Timestamp(int n)=>TimeSpan.FromTicks((long)n*TimeSpan.TicksPerSecond/fps);
    public async Task Put(byte[] bytes)
    {
        if(bytes.Length!=width*height*4)throw new InvalidDataException("Window size changed");
        if(encoding.IsCompleted)await encoding;
        await frames.Writer.WriteAsync(bytes).AsTask().WaitAsync(TimeSpan.FromSeconds(12));
    }
    public async Task Finish()
    {
        frames.Writer.TryComplete();
        await encoding.WaitAsync(TimeSpan.FromSeconds(40));
    }
    private async Task Transcode(string path)
    {
        var format=VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8,(uint)width,(uint)height);
        format.FrameRate.Numerator=(uint)fps;format.FrameRate.Denominator=1;
        format.PixelAspectRatio.Numerator=format.PixelAspectRatio.Denominator=1;
        var video=new VideoStreamDescriptor(format);
        var audio=new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(NatureAudio.Rate,2,16));
        var source=pcm==null?new MediaStreamSource(video):new MediaStreamSource(video,audio);
        source.Duration=Timestamp(count);source.BufferTime=TimeSpan.Zero;source.CanSeek=false;
        var gate=new SemaphoreSlim(1,1);
        var row=new byte[width*4];
        Exception? drawingError=null;
        source.Starting+=(_,e)=>e.Request.SetActualStartPosition(TimeSpan.Zero);
        source.SampleRequested+=async (_,e)=>
        {
            var request=e.Request;
            var deferral=request.GetDeferral();
            await gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if(pcm!=null && request.StreamDescriptor is AudioStreamDescriptor)
                {
                    if(sound>=count){request.Sample=null;return;}
                    int size=NatureAudio.Rate*4/fps;
                    var music=MediaStreamSample.CreateFromBuffer(pcm.AsBuffer(size*sound,size),Timestamp(sound));
                    music.Duration=Timestamp(sound+1)-Timestamp(sound);
                    request.Sample=music;
                    sound++;
                    return;
                }
                if(next>=count || !await frames.Reader.WaitToReadAsync().ConfigureAwait(false))
                {request.Sample=null;return;}
                var bytes=await frames.Reader.ReadAsync().ConfigureAwait(false);
                for(int y=0;y<height/2;y++)
                {
                    int a=y*row.Length,b=(height-1-y)*row.Length;
                    System.Buffer.BlockCopy(bytes,a,row,0,row.Length);
                    System.Buffer.BlockCopy(bytes,b,bytes,a,row.Length);
                    System.Buffer.BlockCopy(row,0,bytes,b,row.Length);
                }
                var sample=MediaStreamSample.CreateFromBuffer(bytes.AsBuffer(),Timestamp(next));
                sample.Duration=Timestamp(next+1)-Timestamp(next);
                request.Sample=sample;
                next++;
            }
            catch(Exception ex){drawingError=ex;request.Sample=null;}
            finally {gate.Release();deferral.Complete();}
        };
        var p=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
        p.Audio=pcm==null?null:AudioEncodingProperties.CreateAac(48000,2,128000);
        p.Video.Width=(uint)width;p.Video.Height=(uint)height;
        p.Video.FrameRate.Numerator=(uint)fps;p.Video.FrameRate.Denominator=1;
        p.Video.PixelAspectRatio.Numerator=p.Video.PixelAspectRatio.Denominator=1;
        p.Video.Bitrate=pcm==null?3300000u:8750000u;
        var engine=new MediaTranscoder{HardwareAccelerationEnabled=false,AlwaysReencode=true};
        using var file=File.Open(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read);
        using var destination=file.AsRandomAccessStream();
        var task=await engine.PrepareMediaStreamSourceTranscodeAsync(source,destination,p);
        if(!task.CanTranscode)throw new InvalidOperationException(task.FailureReason.ToString());
        await task.TranscodeAsync();
        await destination.FlushAsync();
        if(drawingError!=null)throw drawingError;
        if(pcm!=null && sound!=count)throw new InvalidDataException($"Transcoded {sound} of {count} audio packets");
        if(next!=count)throw new InvalidDataException($"Transcoded {next} of {count}");
    }
}

public sealed partial class MainWindow
{
    private async Task InspectMovie(bool shortTest,Func<string,FrameworkElement?,Task> shot)
    {
        const int fps=15;
        int seconds=shortTest?3:60;
        var scenes=shortTest?new[]{"day","rain"}:Scenes.Select(x=>x.Key).ToArray();
        _vm.Prefs.AutoRefresh=false;
        _vm.Prefs.Ambient=false;
        _vm.Prefs.ShowPerson=true;
        ToggleExpansion();
        await Task.Delay(770);
        var frame=new RenderTargetBitmap();
        double scale=Root.XamlRoot.RasterizationScale;
        int w=(int)(Hero.ActualWidth/scale),h=(int)(Hero.ActualHeight/scale);
        await frame.RenderAsync(Hero,w,h);
        int width=frame.PixelWidth,height=frame.PixelHeight;
        var video=new InspectionMovie(Path.Combine(Probe.Dir,"inspection.mp4"),width,height,fps,scenes.Length*fps*seconds);
        var log=Path.Combine(Probe.Dir,"samples.csv");
        File.WriteAllText(log,"scene,second,elapsed_s,frames,simulation_s,gesture,hip_x,hip_y,hand_x,hand_y,grip,umbrella,brushes,sha256\n");
        int unique=0, checkedFrames=0;
        Probe.Write($"Stream {width}x{height} {fps} fps x {scenes.Length*seconds}s");
        foreach(string key in scenes)
        {
            _vm.Prefs.Quality=MotionQuality.Still;
            SetPreview(key);
            if(key=="day")SpeedSlider.Value=0;
            for(int i=0;i<115 && (_isDecoding || _atmosphere.Blend.Key!=key || _atmosphere.Blend.InFlight);i++)await Task.Delay(45);
            if(_atmosphere.Blend.Key!=key || _isDecoding || _atmosphere.Running) throw new Exception("Still "+key);
            await shot("static-"+key,Hero);
            _vm.Prefs.Quality=MotionQuality.Standard; AnimateScene();
            await Task.Delay(930);
            if(!_atmosphere.Ready || !_atmosphere.Running)throw new Exception("Not running");
            var rig=_atmosphere.Motion;
            int taps=rig.TouchCount,sweeps=rig.BrushCount,draws=_atmosphere.Frames;
            var hashes=new HashSet<string>();
            var watch=Stopwatch.StartNew();
            double maxLate=0;
            for(int j=0;j<fps*seconds;j++)
            {
                double due=1000d*j/fps;
                double sleep=due-watch.Elapsed.TotalMilliseconds;
                if(sleep>0)await Task.Delay(TimeSpan.FromMilliseconds(sleep));
                maxLate=Math.Max(maxLate,watch.Elapsed.TotalMilliseconds-due);
                await frame.RenderAsync(Hero,w,h);
                byte[] pixels=(await frame.GetPixelsAsync()).ToArray();
                int middle=width*height/2;
                if(pixels[(middle+4)*4+3]<240 || pixels[(middle+width-5)*4+3]<240)throw new Exception("Blank panorama margin");
                if(j%fps==0)
                {
                    var digest=Convert.ToHexString(SHA256.HashData(pixels));
                    hashes.Add(digest);
                    File.AppendAllText(log,FormattableString.Invariant($"{key},{j/fps},{watch.Elapsed.TotalSeconds:F3},{_atmosphere.Frames},{_atmosphere.SimTime:F3},{rig.Gesture},{rig.Hip.X:F3},{rig.Hip.Y:F3},{rig.FarWrist.X:F3},{rig.FarWrist.Y:F3},{rig.Grip:F4},{rig.Canopy:F3},{rig.BrushCount-sweeps},{digest}")+"\n");
                }
                if(key=="rain" && (rig.Canopy<.999f || rig.UmbrellaGrip!=rig.Far.Wrist))throw new Exception("Lost umbrella");
                if(key=="day" && rig.Grip>.01f)throw new Exception("Calm grip");
                await video.Put(pixels);
                checkedFrames++;
            }
            if(watch.Elapsed.TotalSeconds<seconds)await Task.Delay(TimeSpan.FromSeconds(seconds)-watch.Elapsed);
            unique+=hashes.Count;
            Probe.Write($"{key} {watch.Elapsed.TotalSeconds:F2}s, unique {hashes.Count}/{seconds}, updates {_atmosphere.Frames-draws}, touches {rig.TouchCount-taps}, snow contacts {rig.BrushCount-sweeps}, max sample lag {maxLate:F1}ms");
            if(_atmosphere.DrawErrors>0 || hashes.Count!=seconds || key=="day" && taps!=rig.TouchCount ||
                key=="snow" && !shortTest && rig.BrushCount==sweeps)throw new Exception("Inspection "+key);
        }
        await video.Finish();
        Probe.Write($"PASS inspection, {checkedFrames} frames {unique}/{scenes.Length*seconds} unique per-scene seconds");
    }
}
#endif
