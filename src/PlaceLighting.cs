using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using Windows.Graphics.Imaging;
using static System.MathF;

namespace Oblivious;

internal static class PlaceLighting
{
#if VERIFY
    // Disconnect an individual source or the whole installation on a fresh decode.
    public static int? SoloLight;
#endif
    internal static async Task<(BitmapSource Image,SurfaceData? Surface)> LoadAsync(PlaceEntry place, SceneWeather weather, CancellationToken ct)
    {
#if VERIFY
        int? solo=SoloLight;
#endif
        var pixels=await Task.Run(async () =>
        {
            ct.ThrowIfCancellationRequested();
            using var file=File.OpenRead(place.ImageFile);
            if(file.Length>18*1024*1024)throw new InvalidDataException("Oversized artwork.");
            var plan=place.Plan;
            if(plan!=null)
            {
                string hash=Convert.ToHexString(SHA256.HashData(file).AsSpan(0,8));
                file.Position=0;
                if(plan.Stamp!=hash)plan=null;
#if VERIFY
                if(plan!=null && solo.HasValue)
                {
                    int id=solo.Value;
                    var axes=(plan.ReflectionAxes??[]).Where(a=>a[0]<=id && a[1]>=id)
                        .Select(a=>new float[]{0,0}.Concat(a.Skip(2)).ToArray()).ToArray();
                    plan=plan with { Lamps=id<0 ? [] : [plan.Lamps[id]],ReflectionAxes=axes };
                }
#endif
            }
            using var stream=file.AsRandomAccessStream();
            var decoder=await BitmapDecoder.CreateAsync(stream);
            if (decoder.PixelWidth is < 512 or > 4096 || decoder.PixelHeight is < 170 or > 2048 ||
                Abs((float)decoder.PixelWidth/decoder.PixelHeight-3)>.08f)
                throw new InvalidDataException("Invalid place image size.");
            var data=await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
                new BitmapTransform(), ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            var bgra=data.DetachPixelData();
            int w=(int)decoder.PixelWidth, h=(int)decoder.PixelHeight;
            if (bgra.Length!=w*h*4) throw new InvalidDataException("Unexpected pixel buffer");
            if(plan?.Code=="120106")new TianjinEye(bgra,w).Render(h);
            if(plan?.Code=="440306")new BayGlory(bgra,w).Render(h);
            if(plan?.Code=="500114")BridgeLanterns.Paint(bgra,w,h,place.Plan!);
            if(plan!=null)PlaceLettering.Render(plan.Code,bgra,w,h);
            var map=plan!=null ? new SurfaceData(plan,bgra,w,h,ct):null;
#if VERIFY
            if(PixelAudit.Enabled && weather.Key=="day" && map!=null)
                await PixelAudit.SavePlate(map,bgra,w,h);
#endif
            Relight(bgra,w,h,map,weather with { Landscape=place },ct);
            if(map!=null)BackdropMargin.Apply(ref bgra,w,ref h,map.Plan,ct);
            return (bgra,w,h,map);
        },ct);
        ct.ThrowIfCancellationRequested();
        var image=new WriteableBitmap(pixels.w,pixels.h);
        using var buffer=image.PixelBuffer.AsStream();
        buffer.Write(pixels.bgra);
        image.Invalidate();
        return (image,pixels.map);
    }

    private static float Unit(float x)=>Math.Clamp(x,0,1);
    private static byte Clip(float x)=>(byte)Math.Clamp(x,0,255);

    private static void Relight(byte[] pixels,int w,int h,SurfaceData? map,SceneWeather s,CancellationToken ct)
    {
        bool midnight=s.Night, twilight=s.Key=="dusk",fog=s.Key=="fog",rain=s.Rain,snow=s.Snow;
        var sun=SunLight.For(s);
        bool wet=rain || snow, soft=s.Key is "overcast" or "fog" or "storm" or "rain" or "snow";
        var (sat,red,green,blue,lift)=s.Key switch
        {
            "cloud" => (.87f,.92f,.96f,1f,3f),
            "overcast" => (.53f,.78f,.815f,.86f,16f),
            "rain" => (.52f,.52f,.63f,.71f,15f),
            "storm" => (.45f,.35f,.40f,.54f,10f),
            "fog" => (.43f,.62f,.69f,.73f,31f),
            "snow" => (.25f,.77f,.84f,.91f,22f),
            "dusk" => (.74f,.91f,.59f,.586f,5f),
            "night" => (.52f,.115f,.202f,.375f,3f),
            "cloudnight" => (.39f,.122f,.185f,.303f,5f),
            _ => (.932f,.974f,.96f,.934f,1f)
        };
        if(midnight && s.Key is not ("night" or "cloudnight"))
        {
            red*=.32f;green*=.39f;blue*=.54f;lift*=.34f;
        }
        var source=(byte[])pixels.Clone();
        const int W=SurfaceData.W,H=SurfaceData.H;
        // Separate binary support for reflections/contact from continuous colour
        // transfer. A conservative outline on open water must never become a seam.
        var mean=new float[W*H];
        var blend=new System.Numerics.Vector2[W*H];
        if(map!=null)
        {
            // Local average for ambient occlusion and de-lighting sunlit pavement.
            var rows=new System.Numerics.Vector3[W*H];
            System.Numerics.Vector3 Value(int k)=>new(map.Luminance[k],
                map[k]==RegionKind.Water?1:0,map[k]==RegionKind.Ground?1:0);
            for(int y=0;y<H;y++)
            {
                System.Numerics.Vector3 sum=default;
                for(int x=-5;x<W;x++)
                {
                    if(x+5<W)sum+=Value(y*W+x+5);
                    if(x>=6)sum-=Value(y*W+x-6);
                    if(x>=0)rows[y*W+x]=sum/(1+Min(5,x)+Min(5,W-1-x));
                }
            }
            for(int x=0;x<W;x++)
            {
                System.Numerics.Vector3 sum=default;
                for(int y=-5;y<H;y++)
                {
                    if(y+5<H)sum+=rows[(y+5)*W+x];
                    if(y>=6)sum-=rows[(y-6)*W+x];
                    if(y<0)continue;
                    int at=y*W+x;
                    var sample=sum/(1+Min(5,y)+Min(5,H-1-y));
                    mean[at]=sample.X;
                    blend[at]=new(Unit(sample.Y),Unit(sample.Z));
                }
            }
        }
        float sunshine=sun.Direct, atmosphere=sun.Warm;
        if(map!=null && sunshine>.01f && !midnight)CanopyShadows.Project(map,sun,ct);
        float hourGlow=twilight && s.WallTime!=default ? Unit((sun.Elevation+.17f)*4.6f):1;
        Parallel.For(0,h,new ParallelOptions{MaxDegreeOfParallelism=4,CancellationToken=ct},y=>
        {
            float v=(y+.5f)/h;
            int my=y*H/h;
            float mist=Unit(1-Abs(v-.535f)*1.87f);
            float distance=Unit(1.35f-1.47f*v);
            float high=Unit(1.12f-v*1.68f);
            float breakUp=Cos(y*.77f+Sin(y*.23f));
            for(int x=0;x<w;x++)
            {
                int i=(y*w+x)*4, k=my*W+x*W/w;
                float u=(x+.5f)/w;
                float r=source[i+2],g=source[i+1],b=source[i];
                float lum=.213f*r+.715f*g+.072f*b;
                var zone=map?[k]??RegionKind.None;
                bool ground=zone==RegionKind.Ground;
                float lake=blend[k].X,paving=blend[k].Y;
                bool sky=(zone&RegionKind.Sky)!=0;
                float occlusion=map==null?0:Unit((mean[k]-lum/255)*2.8f);
                // Continuous chroma transfers for colour grading. Conservative hard masks
                // must not print a polygon outline into the sky during dusk or rain.
                float clear=Unit((b-g+11)/30)*Unit((b-r+3)/43)*Unit((b-119)/76)*Unit((.745f-v)*4.5f);
                clear*=1-Unit(lake+paving);
                float baseTone=lum;
                if(soft)
                {
                    float pavement=lum*.22f+mean[k]*68.85f+72;
                    baseTone=lum*lake+pavement*paving+(lum*.86f+19)*Unit(1-lake-paving);
                }
                float R=(baseTone+(r-lum)*sat)*red+lift*.90f;
                float G=(baseTone+(g-lum)*sat)*green+lift;
                float B=(baseTone+(b-lum)*sat)*blue+lift*1.064f;
                float shade=1-.102f*occlusion*(1-clear);
                R*=shade; G*=shade; B*=shade;
                if(soft && !midnight)
                {
                    float silver=clear*(s.Key=="storm"?.5f:.82f);
                    float l=(R+G+B)/3;
                    R+=(l+5-R)*silver;G+=(l+9-G)*silver;B+=(l+17-B)*silver;
                }
                if(sunshine>.001f && !midnight)
                {
                    float facing=Unit(.5f+sun.Side*(u-.5f));
                    float lit=sunshine*(.1f+.9f*facing)*(1-occlusion)*(1-.78f*clear);
                    lit*=1-paving*Unit(.48f-.55f*breakUp*.035f-.41f*facing);
                    if(ground && map?.LeafShade is {} leaves && leaves[k]>0)
                    {
                        float shadow=leaves[k]/255f;
                        lit*=1-shadow;
                        float cover=shadow*sunshine;
                        R*=1-.27f*cover;G*=1-.22f*cover;B*=1-.155f*cover;
                    }
                    R+=lit*(18+atmosphere*27);G+=lit*14;B+=lit*(6-atmosphere*9);
                }
                if(twilight)
                {
                    float heat=clear*Unit(.17f+v*1.73f);
                    float toward=Unit(.55f+sun.Side*(u-.5f));
                    R+=heat*(128+62*toward)+high*10;
                    G+=heat*(s.Morning?68:46);
                    B+=high*48-heat*37;
                    R+=.24f*lum*lake;G+=.11f*lum*lake;
                    R*=.52f+.48f*hourGlow;G*=.52f+.48f*hourGlow;B*=.72f+.28f*hourGlow;
                }
                if(midnight)
                {
                    float air=(.3f+mist)*clear*(s.OpaqueCloud?.21f:1);
                    R+=air*4;G+=air*9;B+=air*28;
                    float roll=1-high*.33f*clear;
                    R*=roll;G*=roll;B*=roll;
                    G+=3*lake;B+=8*lake;
                    float bounce=Unit((lum-25)/135)*(1-clear)*Unit(v*3.8f);
                    R+=8*bounce;G+=11*bounce;B+=14*bounce;
                    if(s.Landscape?.Code=="420116" && u>.719f && u<.757f && v>.33f && v<.52f)
                    {
                        float iron=Unit((r-g-33)/80);
                        R+=iron*24;G+=iron*4;
                    }
                }
                if(fog || wet)
                {
                    float amount=(fog?.79f:snow?.22f:.16f)*Unit(.49f*distance+mist*.72f);
                    amount*=1-.72f*paving;
                    R+=( (midnight?28:191)-R)*amount;
                    G+=( (midnight?42:205)-G)*amount;
                    B+=( (midnight?67:220)-B)*amount;
                }
                if(snow && lake<.999f && clear<.48f && !sky)
                {
                    float above=source[Math.Max(i%(4*w),i-w*12)+1];
                    float ledge=Unit((g-above-6)/56)*.67f+Unit((lum-98)/160)*.25f;
                    float cover=(.83f-.28f*occlusion)*paving+ledge*Unit(1-lake-paving);
                    float frost=Unit(cover)*Unit((.48f-clear)*8);
                    R+=((midnight?51:239)-R)*frost;
                    G+=((midnight?84:247)-G)*frost;
                    B+=((midnight?123:252)-B)*frost;
                }
                if(ground && rain)
                {
                    // Patches of sky sheen on wet material, no global upside-down copy.
                    float puddle=Unit(.32f+1.4f*(mean[k]-.46f)+.19f*breakUp+.22f*Cos(x*.02f+y*.21f+breakUp*1.7f));
                    float reflection=puddle*Unit((v-.64f)*3)*(midnight?.4f:1);
                    float sheen=Unit(paving*2-1);
                    R+=sheen*(reflection*23-R*.09f);G+=sheen*(reflection*32-G*.08f);B+=sheen*(reflection*39-B*.065f);
                }
                pixels[i+2]=Clip(R);pixels[i+1]=Clip(G);pixels[i]=Clip(B);pixels[i+3]=255;
            }
        });
        // Preserve the dark metal edge on thin, backlit shafts that otherwise
        // disappear when the night palette is downsampled to banner size.
        // This is silhouette contrast, so it also applies with the lights off.
        if(midnight && map?.Plan.Posts is {} posts)
        {
            foreach(var post in posts)
            {
                float cx=post[0]*w*.01f, cy=post[1]*h*.01f, end=post[2]*h*.01f;
                float radius=post[3]*h*.0005f;
                for(int y=(int)cy;y<end;y++)
                for(int x=Math.Max(0,(int)(cx-radius-1));x<Min(w,cx+radius+2);x++)
                {
                    int j=(y*w+x)*4;
                    float dx=x+.5f-cx;
                    float alpha=Unit(radius+.56f-Abs(dx))*Unit((end-y)*.38f);
                    float edge=Unit(1-Abs(dx+.68f*radius))*.52f;
                    float shade=.63f-.19f*edge;
                    for(int k=0;k<3;k++)
                        pixels[j+k]=Clip(pixels[j+k]*(1-alpha*shade)+alpha*(3+edge*21));
                }
            }
        }
        if((midnight || twilight) && map!=null)CityLights.Apply(pixels,source,w,h,map,s,ct);
    }
}
