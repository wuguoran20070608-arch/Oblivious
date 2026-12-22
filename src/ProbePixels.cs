#if VERIFY
using Microsoft.Graphics.Canvas;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using System.Numerics;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace Oblivious;

// Diagnostic buffers are emitted only by the verifier. No desktop pixels or
// location fixes are sampled. Coordinates are exactly those of the frame just drawn.
internal static class PixelAudit
{
    public static bool Enabled;
    public static string Folder=>Path.Combine(Probe.Dir,"masks");
    public static string Table=>Path.Combine(Probe.Dir,"pixels.csv");
    public static void Open()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Table,"code,weather,layout,width,height,sole_px,star_px,surface_px,light_px,reflection_px,halo_px,fringe_px,outside_px,unexpected,detail\n");
    }
    public static async Task<(int Width,int Height,byte[] Data)> Read(FrameworkElement element)
    {
        // Render in native pixels first. Truncating 235 / 2 before RenderAsync
        // would lose a row on the 200% desktop and would offset the mask.
        var frame=new RenderTargetBitmap();
        await frame.RenderAsync(element);
        var data=(await frame.GetPixelsAsync()).ToArray();
        int w=(int)Math.Round(element.ActualWidth),h=(int)Math.Round(element.ActualHeight);
        if(w==frame.PixelWidth && h==frame.PixelHeight)return (w,h,data);
        var gpu=CanvasDevice.GetSharedDevice();
        using var bmp=CanvasBitmap.CreateFromBytes(gpu,data,frame.PixelWidth,frame.PixelHeight,
            Windows.Graphics.DirectX.DirectXPixelFormat.B8G8R8A8UIntNormalized,96);
        using var normalized=new CanvasRenderTarget(gpu,w,h,96);
        using(var ds=normalized.CreateDrawingSession())
        {
            ds.Clear(Color.FromArgb(255,0,0,0));
            ds.DrawImage(bmp,new Windows.Foundation.Rect(0,0,w,h),bmp.Bounds);
        }
        return (w,h,normalized.GetPixelBytes());
    }
    public static async Task SavePlate(SurfaceData map,byte[] pixels,int w,int h)
    {
        string path=Path.Combine(Folder,map.Plan.Code+"-zones.bin");
        if(File.Exists(path))return;
        var data=new byte[SurfaceData.W*SurfaceData.H];
        for(int i=0;i<data.Length;i++)data[i]=(byte)map[i];
        File.WriteAllBytes(path,data);
        if(map.Plan.Code is "120106" or "440306" or "320114" or "440112" or "440310" or "430104" ||
            Environment.GetEnvironmentVariable("OB_RECORD_PLATE")=="1")
            await Save(map.Plan.Code+"-plate",w,h,pixels);
    }
    public static async Task Save(string name,int w,int h,byte[] pixels)
    {
        using var file=File.Create(Path.Combine(Folder,name+".png"));
        using var stream=file.AsRandomAccessStream();
        var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Ignore,(uint)w,(uint)h,96,96,pixels);
        await encoder.FlushAsync();
    }
}

internal sealed partial class LandscapePainter
{
    private readonly record struct PixelMark(float X,float Y,float Rx,float Ry,bool Star,float Rain);
    private readonly List<PixelMark> particleMarks=new();
    private readonly List<(string Path,Matrix3x2 Pose)> footMarks=new();

    internal byte[] RasterizeMarks(int width,int height)
    {
        using var buffer=new CanvasRenderTarget(device,width,height,96);
        using(var pass=buffer.CreateDrawingSession())
        {
            pass.Clear(Color.FromArgb(255,0,0,0));
            var projection=Matrix3x2.CreateScale(width/w,height/h);
            pass.Transform=projection;
            foreach(var mark in particleMarks)
            {
                var color=mark.Star?Color.FromArgb(255,0,255,0):Color.FromArgb(255,0,0,255);
                pass.FillEllipse(mark.X,mark.Y,mark.Rx,mark.Ry,color);
                if(mark.Rain>0)pass.DrawEllipse(mark.X,mark.Y,mark.Rx,mark.Rain,color,.6f);
            }
            for(int i=0;i<footMarks.Count;i++)
            {
                var (path,pose)=footMarks[i];
                pass.Transform=pose*projection;
                pass.FillGeometry(PathFor(path),Color.FromArgb(255,255,0,0));
            }
        }
        return buffer.GetPixelBytes();
    }
}

public sealed partial class MainWindow
{
    private async Task<int> AuditVisible(PlaceEntry place,string key,string layout,SurfaceData map,
        bool person,int stars,int ripples)
    {
        var name=place.Code+"-"+key+"-"+layout;
        int w=(int)Math.Round(Hero.ActualWidth),h=(int)Math.Round(Hero.ActualHeight);
        var projection=ArtFrame.Fit((float)Hero.ActualWidth,(float)Hero.ActualHeight,place);
        var marks=_atmosphere.DrawIds(w,h);
        byte[]? lighting=null;
        var plan=map.Plan;
        if(map.LightLabels!=null)
        {
            // Send IDs back through the ACTUAL XAML ImageBrush, including the
            // overscan, panning and split margin. Do not synthesize this crop in CPU code.
            var brush=_photos[_atmosphere.Blend.Target];
            var real=(BitmapSource)brush.ImageSource;
            var diagnostic=new WriteableBitmap(real.PixelWidth,real.PixelHeight);
            using(var stream=diagnostic.PixelBuffer.AsStream())
            {
                int offset=real.PixelHeight*real.PixelWidth-map.LightLabels.Length;
                var bgra=new byte[diagnostic.PixelWidth*diagnostic.PixelHeight*4];
                for(int j=3;j<bgra.Length;j+=4)bgra[j]=255;
                for(int i=0;i<map.LightLabels.Length;i++)
                {
                    int channel=map.LightLabels[i];
                    if(channel!=0)bgra[4*(i+offset)+(3-channel)]=255;
                }
                stream.Write(bgra);
            }
            diagnostic.Invalidate();
            var layers=Hero.Children.Skip(1).Select(child=>(child,child.Opacity)).ToArray();
            var backdrop=Hero.Background;
            try
            {
                foreach(var item in layers)item.child.Opacity=0;
                Hero.Background=new Microsoft.UI.Xaml.Media.SolidColorBrush(Color.FromArgb(255,0,0,0));
                brush.ImageSource=diagnostic;
                // Reuse the actual parent window's composition clip. WinUI may include
                // off-canvas child bounds when capturing a Canvas in isolation.
                var frame=await PixelAudit.Read(Hero);
                if(frame.Width!=w || frame.Height!=h)throw new InvalidDataException($"Pixel layout {w}x{h} actual {frame.Width}x{frame.Height}");
                lighting=frame.Data;
            }
            finally
            {
                brush.ImageSource=real;
                Hero.Background=backdrop;
                foreach(var item in layers)item.child.Opacity=item.Opacity;
            }
        }
        int left=0,right=0,sole=0,dots=0,ripple=0,lights=0,reflections=0,halo=0,outside=0,fringe=0,invalid=0;
        string detail="";
        var center=Stage.Layout((float)Hero.ActualWidth,(float)Hero.ActualHeight,_committed,_atmosphere.ClearWidth,_atmosphere.HeaderHeight).FootX;
        // Classify the final pixels, allowing a one-pixel antialias transition
        // at the edge. Count and report every such edge sample independently.
        float scalex=(float)Hero.ActualWidth/w,scaley=(float)Hero.ActualHeight/h;
        void Validate(int x,int y,int kind)
        {
            float px=(x+.5f)*scalex,py=(y+.5f)*scaley;
            bool Good(float sx,float sy)
            {
                float u=projection.U(sx),v=projection.V(sy);
                if(u<0 || v<0 || u>=1 || v>=1)return false;
                var zone=map[SurfaceData.Index(u,v)];
                return kind switch
                {
                    0=>StagePlan.Inside(plan.Floor,100*u,100*v) && !StagePlan.Inside(plan.Water,100*u,100*v)
                         && !StagePlan.Inside(plan.Front??[],100*u,100*v) && !StagePlan.Inside(plan.Barrier??[],100*u,100*v),
                    1=>(zone&RegionKind.Clear)!=0 && StagePlan.Inside(plan.Sky,100*u,100*v),
                    2 or 4=>zone==RegionKind.Water && StagePlan.Inside(plan.Water,100*u,100*v),
                    3=>zone==RegionKind.None && !StagePlan.Inside(plan.Water,100*u,100*v) &&
                         !StagePlan.Inside(plan.Floor,100*u,100*v) && !StagePlan.Inside(plan.Front??[],100*u,100*v),
                    _=>false
                };
            }
            if(Good(px,py))return;
            for(int oy=-1;oy<=1;oy++)
            for(int ox=-1;ox<=1;ox++)
                if(Good(px+ox*scalex,py+oy*scaley)){fringe++;return;}
            if(outside++==0)detail=$"layer {kind} at {x}/{y} uv {projection.U(px):F4}/{projection.V(py):F4}";
        }
        for(int y=0;y<h;y++)
        for(int x=0;x<w;x++)
        {
            int j=4*(y*w+x);
            if(marks[j+2]>=24){sole++;if(x<center)left++;else right++;Validate(x,y,0);}
            if(marks[j+1]>=24){dots++;Validate(x,y,1);}
            if(marks[j]>=24){ripple++;Validate(x,y,2);}
            if(lighting==null)continue;
            if(lighting[j+2]>=24){lights++;Validate(x,y,3);}
            if(lighting[j+1]>=24){reflections++;Validate(x,y,4);}
            if(lighting[j]>=24)halo++;
        }
        if(person!=(sole>0) || person && (left==0 || right==0))invalid++;
        if(stars>0 && dots==0 || stars==0 && dots>0)invalid++;
        if(ripples>0 && ripple==0 || ripples==0 && ripple>0)invalid++;
        if(map.EmitterPixels==0 && lights>0 || map.ReflectionPixels==0 && reflections>0)invalid++;
        if(layout=="full" && map.EmitterPixels>500 && lights+halo==0 && projection.Left>=-2)invalid++;
        // Keep both channel maps for every borderline sample in the additional
        // motion, lighting and solar runs, so Review --fringe can replay it.
        if(layout is "full" or "banner" or "slim" || outside+invalid+fringe>0)
        {
            if(marks.Length>0 && sole+dots+ripple>0)await PixelAudit.Save(name+"-motion",w,h,marks);
            if(lighting!=null)await PixelAudit.Save(name+"-light",w,h,lighting);
        }
        var row=FormattableString.Invariant($"{place.Code},{key},{layout},{w},{h},{sole},{dots},{ripple},{lights},{reflections},{halo},{fringe},{outside},{invalid},{detail}");
        File.AppendAllText(PixelAudit.Table,row+"\n");
        return outside+invalid;
    }
}
#endif
