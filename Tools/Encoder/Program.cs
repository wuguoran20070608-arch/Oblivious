using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Media.Core;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;
using Windows.Graphics.Imaging;

if (args.Length==2 && args[0]=="--test")
{
    var file=Path.GetFullPath(args[1]);
    const int w=1080,h=256;
    using var f=File.Open(file,FileMode.CreateNew,FileAccess.Write);
    var row=new byte[w*4];
    for (int n=0;n<60;n++)
    for (int y=0;y<h;y++){
        for (int x=0;x<w;x++){
            row[x*4]= (byte)(y>=h/2?230:40);
            row[x*4+1]= (byte)(x>=w/2?230:40);
            row[x*4+2]= (byte)(y<h/2?230:40);
            if(x>=n*16 && x<n*16+72) row[x*4]=row[x*4+1]=row[x*4+2]=255;
            row[x*4+3]=255;
        }
        f.Write(row);
    }
    return;
}
if (args.Length>=2 && args[0]=="--probe")
{
    string path=Path.GetFullPath(args[1]);
    var file=await StorageFile.GetFileFromPathAsync(path);
    var info=await file.Properties.GetVideoPropertiesAsync();
    var clip=await MediaClip.CreateFromFileAsync(file);
    var composition=new MediaComposition();
    composition.Clips.Add(clip);
    Console.WriteLine("Embedded tracks "+clip.EmbeddedAudioTracks.Count);
    foreach(var track in clip.EmbeddedAudioTracks)
    {
        var props=track.GetAudioEncodingProperties();
        Console.WriteLine($"{props.Subtype} {props.ChannelCount}ch {props.SampleRate}Hz {props.Bitrate}bps");
    }
    TimeSpan mark=args.Length>2?TimeSpan.FromSeconds(double.Parse(args[2],CultureInfo.InvariantCulture)):TimeSpan.FromTicks(info.Duration.Ticks/2);
    using var thumb=await composition.GetThumbnailAsync(mark, (int)info.Width,(int)info.Height,VideoFramePrecision.NearestFrame);
    var bitmap=await BitmapDecoder.CreateAsync(thumb);
    var px=(await bitmap.GetPixelDataAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore,new BitmapTransform(),ExifOrientationMode.IgnoreExifOrientation,ColorManagementMode.DoNotColorManage)).DetachPixelData();
    Console.WriteLine($"{info.Width}x{info.Height}, {info.Duration}, {info.Bitrate} bits/s, decoded {px.Length} bytes");
    if(args.Length>=4)
    {
        using var proof=File.Create(args[3]);
        using var proofStream=proof.AsRandomAccessStream();
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,proofStream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore,info.Width,info.Height,96,96,px);
        await encoder.FlushAsync();
    }
    foreach ((int x,int y) in new[] { (1,1), ((int)info.Width-2,1),(1,(int)info.Height-2),((int)info.Width-2,(int)info.Height-2) }) {
       int i=checked((int)((y*info.Width+x)*4));
       Console.WriteLine($"({x},{y}) RGB {px[i+2]} {px[i+1]} {px[i]}");
    }
    return;
}
if(args.Length<5||args.Length>6){
    Console.Error.WriteLine("Usage: clip input.bgra output.mp4 width height fps");
    Environment.ExitCode=2;
    return;
}
int width=int.Parse(args[2],CultureInfo.InvariantCulture),height=int.Parse(args[3],CultureInfo.InvariantCulture),fps=int.Parse(args[4],CultureInfo.InvariantCulture);
if(width<2||height<2||width%2!=0||height%2!=0||fps<1||fps>120)throw new ArgumentException("Expected even dimensions and 1..120 fps.");
int frameSize=checked(width*height*4);
using var input=File.OpenRead(Path.GetFullPath(args[0]));
if(input.Length<frameSize||input.Length%frameSize!=0)throw new InvalidDataException("Expected integral frame count.");
int count=checked((int)(input.Length/frameSize)), next=0;
TimeSpan Timestamp(int n)=>TimeSpan.FromTicks((long)n*TimeSpan.TicksPerSecond/fps);
string output=Path.GetFullPath(args[1]);
var format=VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8,(uint)width,(uint)height);
format.FrameRate.Numerator=(uint)fps;
format.FrameRate.Denominator=1;
format.PixelAspectRatio.Numerator=1;
format.PixelAspectRatio.Denominator=1;
using var pcm=args.Length==6?File.OpenRead(Path.GetFullPath(args[5])):null;
int nextAudio=0;
int block=24000/fps*2*2;
if(pcm!=null && (24000%fps!=0||pcm.Length!=block*count)) throw new InvalidOperationException("PCM samples");
var vd=new VideoStreamDescriptor(format);
var ad=new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(24000,2,16));
var source=pcm==null?new MediaStreamSource(vd):new MediaStreamSource(vd,ad);
source.Duration=Timestamp(count);source.BufferTime=TimeSpan.Zero;source.CanSeek=false;
source.Starting += (_,e)=> e.Request.SetActualStartPosition(TimeSpan.Zero);
source.SampleRequested += (_,e) => {
    if(pcm!=null && e.Request.StreamDescriptor is AudioStreamDescriptor)
    {
        lock(pcm) {
            if(nextAudio>=count){e.Request.Sample=null;return;}
            var sampleBytes=new byte[block];
            pcm.ReadExactly(sampleBytes);
            var music=MediaStreamSample.CreateFromBuffer(sampleBytes.AsBuffer(),Timestamp(nextAudio));
            music.Duration=Timestamp(nextAudio+1)-Timestamp(nextAudio);
            e.Request.Sample=music;
            nextAudio++;
        }
        return;
    }
    lock(input){
        if(next>=count){e.Request.Sample=null;return;}
        var bytes=new byte[frameSize];
        input.ReadExactly(bytes);
        // The uncompressed MF RGB source expects bottom-up DIB rows.
        var row=new byte[width*4];
        for(int y=0;y<height/2;y++){
            int a=y*row.Length,b=(height-1-y)*row.Length;
            System.Buffer.BlockCopy(bytes,a,row,0,row.Length);
            System.Buffer.BlockCopy(bytes,b,bytes,a,row.Length);
            System.Buffer.BlockCopy(row,0,bytes,b,row.Length);
        }
        var sample=MediaStreamSample.CreateFromBuffer(bytes.AsBuffer(),Timestamp(next));
        sample.Duration=Timestamp(next+1)-Timestamp(next);
        e.Request.Sample=sample;
        next++;
    }
};
var profile=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
profile.Audio=pcm==null?null:AudioEncodingProperties.CreateAac(48000,2,128000);
profile.Video.Width=(uint)width;
profile.Video.Height=(uint)height;
profile.Video.FrameRate.Numerator=(uint)fps;
profile.Video.FrameRate.Denominator=1;
profile.Video.PixelAspectRatio.Numerator=1;
profile.Video.PixelAspectRatio.Denominator=1;
profile.Video.Bitrate=(uint)Math.Clamp((long)width*height*fps*7/10,2000000,50000000);
var trans=new MediaTranscoder{HardwareAccelerationEnabled=false,AlwaysReencode=true};
using(var stream=File.Open(output,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.Read))
using(var dest=stream.AsRandomAccessStream()){
    var ready=await trans.PrepareMediaStreamSourceTranscodeAsync(source,dest,profile);
    if(!ready.CanTranscode)throw new InvalidOperationException($"Transcode failed: {ready.FailureReason}");
    await ready.TranscodeAsync();
    await dest.FlushAsync();
}
if(pcm!=null && nextAudio!=count)throw new Exception($"Encoded {nextAudio}/{count} soundtrack frames");
if(next!=count) throw new InvalidDataException($"Only {next} of {count} frames encoded");
Console.WriteLine($"{next} frames at {fps} fps, {width}x{height}, {new FileInfo(output).Length} bytes, duration {Timestamp(count)}");


