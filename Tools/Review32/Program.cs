using System.Globalization;
using System.Security.Cryptography;
using System.Runtime.InteropServices.WindowsRuntime;
using Oblivious.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Editing;
using Windows.Storage;
using Windows.Storage.Streams;

CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
if(args is ["--landings",var landingCsv]){Footprints.Run(landingCsv);return;}
if(args is ["--compare",var firstSet,var revised,var differenceFile])
{
    // Account for the two corrected landing positions without mistaking moving
    // features (rain, ripples, etc.) in separate native runs for static edits.
    using var report=new StreamWriter(File.Open(differenceFile,FileMode.CreateNew,FileAccess.Write));
    report.WriteLine("code,weather,layout,mean_abs_channel,changed_over_32,changed_over_96,max_pixel_mean,peak_tile_x,peak_tile_y,peak_tile_mean");
    var files=Directory.GetFiles(firstSet,"*.jpg").Select(Path.GetFileName).Order().ToArray();
    if(files.Length!=5880 || files.Distinct().Count()!=5880)throw new InvalidDataException("Check first capture");
    var done=0;
    foreach(var name in files)
    {
        var parts=name!.Split('.')[0].Split('-');
        var (w,h)=parts[2] switch{"slim"=>(472,222),"banner"=>(1132,235),"full"=>(1132,480),_=>throw new InvalidDataException(name)};
        async Task<byte[]> Decode(string folder)
        {
            using var stream=File.OpenRead(Path.Combine(folder,name));
            using var bytes=stream.AsRandomAccessStream();
            return await Pixels(bytes,w,h);
        }
        var a=await Decode(firstSet);
        var b=await Decode(revised);
        long sum=0;int mid=0,high=0,maximum=0;
        int nx=(w+31)/32;
        var tiles=new int[nx*((h+31)/32)];
        for(int y=0;y<h;y++)
        for(int i=0;i<w;i++)
        {
            int k=(y*w+i)*4;
            int d=Math.Abs(a[k]-b[k])+Math.Abs(a[k+1]-b[k+1])+Math.Abs(a[k+2]-b[k+2]);
            sum+=d;maximum=Math.Max(maximum,d);
            if(d>32*3)mid++;
            if(d>96*3)high++;
            tiles[(y>>5)*nx+(i>>5)]+=d;
        }
        var peak=Array.IndexOf(tiles,tiles.Max());
        // Partial edge blocks also divide by 32 x 32 so the score measures
        // their total visible contribution, without inflating a thin sliver.
        report.WriteLine($"{parts[0]},{parts[1]},{parts[2]},{sum/(3d*w*h):F5},{mid},{high},{maximum/3d:F1},{32*(peak%nx)},{32*(peak/nx)},{tiles[peak]/3072d:F4}");
        if(++done%980==0)Console.WriteLine($"Decoded {done} pairs");
    }
    Console.WriteLine($"PASS {done} pairs of native JPEGs");
    return;
}
if(args is ["--tour",var sourceDirectory,var output])
{
    const int width=1180,height=786;
    var dest=Path.GetFullPath(output);
    if(!File.Exists(dest) || !dest.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase))
        throw new IOException("Specify the joined tour .mp4 file.");
    var tour=new MediaComposition();
    string[] districts=["420111","420106","420116"];
    foreach(var district in districts)
    {
        var input=await StorageFile.GetFileFromPathAsync(Path.GetFullPath(Path.Combine(sourceDirectory,district+".mp4")));
        var clip=await MediaClip.CreateFromFileAsync(input);
        if(Math.Abs(clip.OriginalDuration.TotalSeconds-12)>.06 || clip.EmbeddedAudioTracks.Count>0)
            throw new InvalidDataException(district);
        tour.Clips.Add(clip);
    }
    var movie=await StorageFile.GetFileFromPathAsync(dest);
    var actual=new MediaComposition();
    var result=await MediaClip.CreateFromFileAsync(movie);
    var properties=result.GetVideoEncodingProperties();
    if(result.EmbeddedAudioTracks.Count!=0 || Math.Abs(result.OriginalDuration.TotalSeconds-36)>.06 ||
        properties.Width!=width || properties.Height!=height ||
        Math.Abs(1d*properties.FrameRate.Numerator/properties.FrameRate.Denominator-24)>.05)
        throw new InvalidDataException("Tour container or timing");
    actual.Clips.Add(result);
    // Compare after the edit, including footage from both sides of each cut.
    var used=new HashSet<string>();
    for(int i=0;i<districts.Length;i++)
    {
        var original=new MediaComposition();
        original.Clips.Add(tour.Clips[i].Clone());
        foreach(double t in new[]{.30,2.28,5.15,7.65,10.50,11.76})
        {
            using var src=await original.GetThumbnailAsync(TimeSpan.FromSeconds(t),width,height,VideoFramePrecision.NearestFrame);
            using var copy=await actual.GetThumbnailAsync(TimeSpan.FromSeconds(12*i+t),width,height,VideoFramePrecision.NearestFrame);
            var before=await Pixels(src,width,height);var after=await Pixels(copy,width,height);
            long error=0;
            for(int k=0;k<before.Length;k+=4)
                for(int channel=0;channel<3;channel++)error+=Math.Abs(before[k+channel]-after[k+channel]);
            double mae=error/(3d*width*height);
            if(mae>10 || !used.Add(Convert.ToHexString(SHA256.HashData(after))))
                throw new InvalidDataException($"Unexpected tour frame {i} at {t}: {mae}");
            Console.WriteLine($"{districts[i]} at {12*i+t:F2} s mean channel delta {mae:F3}");
        }
    }
    Console.WriteLine($"PASS tour, {used.Count} samples, {result.OriginalDuration.TotalSeconds:F3}s, 24 fps, 0 audio tracks");
    return;
}
if(args.Length!=3 || args[0] is not ("--fringe" or "--films"))
    throw new ArgumentException("Review --fringe <proof-dir> <new.csv> | --films <movies-dir> <new.csv> | --tour <movies-dir> <joined.mp4>");
string root=Path.GetFullPath(args[1]);
using var writer=new StreamWriter(File.Open(args[2],FileMode.CreateNew,FileAccess.Write)){AutoFlush=true};
static async Task<byte[]> Pixels(IRandomAccessStream stream,int w,int h)
{
    var d=await BitmapDecoder.CreateAsync(stream);
    if(d.PixelWidth!=w || d.PixelHeight!=h)throw new InvalidDataException($"{d.PixelWidth}x{d.PixelHeight}, expected {w}x{h}");
    return (await d.GetPixelDataAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore,
        new BitmapTransform(),ExifOrientationMode.IgnoreExifOrientation,ColorManagementMode.DoNotColorManage)).DetachPixelData();
}
if(args[0]=="--fringe")
{
    string media=Path.Combine(root,"masks");
    var rows=File.ReadLines(Path.Combine(root,"pixels.csv")).Skip(1).Select(s=>s.Split(',')).ToList();
    writer.WriteLine("code,weather,layout,layer,x,y,coverage_255,u,v,nearest_legal_dip,image_border");
    int count=0,frames=0;
    foreach(var row in rows)
    {
        if(row[12]!="0" || row[13]!="0")throw new InvalidDataException(string.Join(",",row));
        if(row[11]=="0")continue;
        int initial=count;
        frames++;
        var place=PlaceIndex.All.Single(p=>p.Code==row[0]);
        var plan=place.Plan!;
        string id=string.Join("-",row.Take(3));
        int w=int.Parse(row[3]),h=int.Parse(row[4]);
        var view=ArtFrame.Fit(w,h,place);
        byte[] map=File.ReadAllBytes(Path.Combine(media,place.Code+"-zones.bin"));
        bool Legal(float x,float y,int key)
        {
            float u=view.U(x),v=view.V(y);
            if(u<0||v<0||u>=1||v>=1)return false;
            var zone=(RegionKind)map[SurfaceData.Index(u,v)];
            bool Inside(float[][]? region)=>StagePlan.Inside(region??[],100*u,100*v);
            return key switch{
                0=>Inside(plan.Floor) && !Inside(plan.Water) && !Inside(plan.Front) && !Inside(plan.Barrier),
                1=>(zone&RegionKind.Clear)!=0 && Inside(plan.Sky),
                2 or 4=>zone==RegionKind.Water && Inside(plan.Water),
                3=>zone==RegionKind.None && !Inside(plan.Water) && !Inside(plan.Floor) && !Inside(plan.Front),
                _=>false
            };
        }
        string[] names=["sole","star","wave","emitter","reflection"];
        foreach(var (kind,start,n) in new[]{("motion",0,3),("light",3,2)})
        {
            string path=Path.Combine(media,id+"-"+kind+".png");
            if(!File.Exists(path))continue;
            using var file=File.OpenRead(path);
            using var stream=file.AsRandomAccessStream();
            var pixels=await Pixels(stream,w,h);
            for(int x=0;x<w;x++)
            for(int y=0;y<h;y++)
            for(int j=0;j<n;j++)
            {
                int value=pixels[4*(y*w+x)+2-j];
                if(value<24)continue;
                int key=start+j;
                float a=x+.5f,b=y+.5f;
                if(Legal(a,b,key))continue;
                float radius=2;
                for(int dx=-16;dx<=16;dx++)
                for(int dy=-16;dy<=16;dy++)
                {
                    float err=MathF.Sqrt(dx*dx+dy*dy)/16;
                    if(err<radius && Legal(a+dx/16f,b+dy/16f,key))radius=err;
                }
                bool edge=x==0 || y==0 || x==w-1 || y==h-1;
                writer.WriteLine($"{row[0]},{row[1]},{row[2]},{names[key]},{x},{y},{value},{view.U(a):F6},{view.V(b):F6},{radius:F4},{(edge?1:0)}");
                count++;
            }
        }
        if(count-initial!=int.Parse(row[11]))throw new InvalidDataException($"tag count {id}: {count-initial} != {row[11]}");
    }
    Console.WriteLine($"PASS fringe replay of {count} pixels in {frames} frames out of {rows.Count}");
    return;
}
writer.WriteLine("code,width,height,seconds,frame_rate,audio,bytes,sha256,distinct,day,expanded,rain,dusk,night,end");
int films=0;
var unique=new HashSet<string>();
foreach(var row in File.ReadAllLines(Path.Combine(root,"films.csv")).Skip(1).Where(v=>v.Length>0).Select(q=>q.Split(',')))
{
    if(row[4]!="288" || row[3]!="24" || row[9]!="0")throw new InvalidDataException("Capture log "+row[0]);
    var f=await StorageFile.GetFileFromPathAsync(Path.Combine(root,row[0]+".mp4"));
    var info=await f.Properties.GetVideoPropertiesAsync();
    var clip=await MediaClip.CreateFromFileAsync(f);
    var v=clip.GetVideoEncodingProperties();
    double fps=(double)v.FrameRate.Numerator/v.FrameRate.Denominator;
    var composition=new MediaComposition();
    composition.Clips.Add(clip);
    if(Math.Abs(info.Duration.TotalSeconds-12)>.06 || Math.Abs(fps-24)>.05 ||
       info.Width!=1180 || info.Height!=786 || clip.EmbeddedAudioTracks.Count!=0)
        throw new InvalidDataException($"Invalid MP4 {row[0]}: {info.Width}x{info.Height}, {fps:F2}, {info.Duration.TotalSeconds}");
    var stamps=new List<string>();
    foreach(double second in new[]{.3,2.28,5.15,7.65,10.5,11.76})
    {
        using var stream=await composition.GetThumbnailAsync(TimeSpan.FromSeconds(second),
            1180,786,VideoFramePrecision.NearestFrame);
        byte[] data=await Pixels(stream,1180,786);
        long mean=0;
        var top=new byte[480*82];
        for(int y=0;y<82;y++)
        for(int x=0;x<480;x++)
        {
            byte g=data[((y+65)*2*1180+2*(x+90))*4+1];
            top[y*480+x]=g;mean+=g;
        }
        if(mean<top.Length*3 || mean>top.Length*251)throw new InvalidDataException($"Blank {row[0]} at {second}");
        stamps.Add(Convert.ToHexString(SHA256.HashData(top))[..16]);
    }
    using var file=File.OpenRead(f.Path);
    var digest=Convert.ToHexString(SHA256.HashData(file));
    if(stamps.Distinct().Count()!=6 || !unique.Add(digest))throw new InvalidDataException("Duplicate sample "+row[0]);
    writer.WriteLine($"{row[0]},{info.Width},{info.Height},{info.Duration.TotalSeconds:F3},{fps:F2},0,{file.Length},{digest},6,{string.Join(",",stamps)}");
    films++;
    if(films%10==0)Console.WriteLine($"Checked {films}");
    composition.Clips.Clear();
}
if(films==0)throw new InvalidDataException("Missing films");
Console.WriteLine($"PASS {films} MP4, {films*6} timed decodes");
