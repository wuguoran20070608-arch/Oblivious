using System.Numerics;
using static System.MathF;

namespace Oblivious.Core;

[Flags] internal enum RegionKind : byte
{
    None=0, Sky=1, Ground=2, Water=4, Foreground=8, Clear=16, Canopy=32, Clouds=64
}

// Masks are derived from the registered artwork once per decode, never by sampling the
// rendered desktop. Small maps stay CPU-side for contact, particle and reflection tests.
internal sealed class SurfaceData
{
    public const int W=720, H=240;
    private readonly RegionKind[] map=new RegionKind[W*H];
    public readonly float[] Luminance=new float[W*H];
    public byte[]? LeafShade {get;set;}
    public readonly float[] Emitter=new float[W];
    public readonly Vector3[] Radiance=new Vector3[W];
    public readonly int[] SurfaceLine=Enumerable.Repeat(H,W).ToArray();
    // One column can cross water, an opaque bridge, and water again.
    // Store the first water pixel visible BELOW each emitter. Reflection
    // samples can only pick up radiance belonging to their own interval.
    public byte[]? WaterBand {get;private set;}
    public int[] Banks {get;private set;}
    public Vector3[] Tint {get;private set;}
    public readonly StagePlan Plan;
    public bool HasWater=>Plan.Water.Length>0;
    public int ClearCount {get;private set;}
    public int EmitterPixels {get;set;}
    public int ReflectionPixels {get;set;}
    public int Escapes {get;set;}
#if VERIFY
    public byte[]? LightLabels;
#endif
    public RegionKind this[int index]=>map[index];
    // The small region map and the full-resolution light buffer have different
    // pixel centres. Allow for the filter footprint at a waterline or a parapet.
    public bool WaterInterior(int x,int y)
    {
        for(int i=Math.Max(0,y-1);i<=Math.Min(H-1,y+1);i++)
        for(int j=Math.Max(0,x-1);j<=Math.Min(W-1,x+1);j++)
            if(map[i*W+j]!=RegionKind.Water)return false;
        return true;
    }
    public bool LitSurface(int x,int y)
    {
        if(map[y*W+x]!=RegionKind.None)return false;
        for(int i=Math.Max(0,y-1);i<=Math.Min(H-1,y+1);i++)
        for(int j=Math.Max(0,x-1);j<=Math.Min(W-1,x+1);j++)
            if(map[i*W+j]!=RegionKind.None)return false;
        return true;
    }
    public static int Index(float u,float v)=>Math.Clamp((int)(v*H),0,H-1)*W+Math.Clamp((int)(u*W),0,W-1);
    public bool Has(float u,float v,RegionKind mask)=>u is >=0 and <=1 && v is >=0 and <=1 && (map[Index(u,v)]&mask)!=0;
    public bool Footprint(float u,float v,float rx,float ry,RegionKind mask)
    {
        if(u-rx<0 || u+rx>=1 || v-ry<0 || v+ry>=1)return false;
        int x1=(int)((u+rx)*W),y1=(int)((v+ry)*H),x0=(int)((u-rx)*W);
        for(int y=(int)((v-ry)*H);y<=y1;y++)
            for(int x=x0;x<=x1;x++)
                if((map[y*W+x]&mask)==0)return false;
        return true;
    }

    public SurfaceData(StagePlan plan,byte[] pixels,int width,int height,CancellationToken ct)
    {
        Plan=plan;
        Banks=SurfaceLine;
        Tint=Radiance;
        for(int y=0;y<H;y++)
        {
            if(y%12==0)ct.ThrowIfCancellationRequested();
            float v=100*(y+.5f)/H;
            int py=(int)((y+.5f)*height/H);
            for(int x=0;x<W;x++)
            {
                float u=100*(x+.5f)/W;
                int j=y*W+x,px=(int)((x+.5f)*width/W);
                int i=(py*width+px)*4;
                int b=pixels[i],g=pixels[i+1],r=pixels[i+2];
                float lum=(.213f*r+.715f*g+.072f*b)/255;
                Luminance[j]=lum;
                if(plan.Front is {Length:>0} && StagePlan.Inside(plan.Front,u,v) ||
                   plan.Barrier is {Length:>0} && StagePlan.Inside(plan.Barrier,u,v))
                    map[j]=RegionKind.Foreground;
                else if(StagePlan.Inside(plan.Floor,u,v))map[j]=RegionKind.Ground;
                else if(StagePlan.Inside(plan.Water,u,v))
                {
                    map[j]=RegionKind.Water;
                    SurfaceLine[x]=Math.Min(y,SurfaceLine[x]);
                }
                // A manually verified physical fixture (lamp head or glazed
                // ridge tile) takes precedence over colour-based classification.
                else if(plan.Fixtures is {Length:>0} && StagePlan.Inside(plan.Fixtures,u,v))
                    map[j]=RegionKind.None;
                // Exclude low-chroma metal with a slight green cast, for instance
                // the shaded outside edge of the Nanjing pedestrian bridge.
                else if(g>43 && ((g-b>Max(6,g*.08f) && g>r+3) ||
                    g>r*.97f && g-b>Max(32,(r-g)*5f)))
                    map[j]=RegionKind.Canopy;
                else if(StagePlan.Inside(plan.Sky,u,v) && b>=g-2 && g>=r-7 && b>=133 && lum>.395f)
                {
                    map[j]=RegionKind.Sky;
                    if(b-r<31 || r>201)map[j]|=RegionKind.Clouds;
                }
            }
        }
        if(HasWater && plan.Lamps.Length>0)
        {
            var bands=new byte[W*H];
            int count=1;
            for(int x=0;x<W;x++)
            {
                int next=-1;
                for(int k=x;k<map.Length;k+=W)
                {
                    if(map[k]!=RegionKind.Water)continue;
                    if(k<W || map[k-W]!=RegionKind.Water)next++;
                    bands[k]=(byte)(next<8?next:255);
                }
                count=Math.Max(count,Math.Min(next+1,8));
            }
            if(count>1)
            {
                Banks=Enumerable.Repeat(H,count*W).ToArray();
                Tint=new Vector3[count*W];
                for(int x=0;x<W;x++)
                {
                    byte layer=255;
                    for(int y=H-1;y>=0;y--)
                    {
                        int k=y*W+x;
                        if(map[k]==RegionKind.Water)
                        {
                            layer=bands[k];
                            if(layer!=255)Banks[layer*W+x]=y;
                        }
                        else bands[k]=layer;
                    }
                }
                WaterBand=bands;
            }
        }
        // Require a full clear patch in the original image, including small dark branches,
        // not just a blue centre sample. Erode margins before allowing a star or a bird.
        for(int y=3;y<H-3;y++)
        for(int x=3;x<W-3;x++)
        {
            int j=y*W+x;
            if(map[j]!=RegionKind.Sky)continue;
            bool ok=true;
            float min=1,max=0;
            for(int yy=y-2;yy<=y+2 && ok;yy++)
            for(int xx=x-2;xx<=x+2;xx++)
            {
                int index=yy*W+xx;
                if((map[index]&(RegionKind.Sky|RegionKind.Clouds))!=RegionKind.Sky){ok=false;break;}
                float lum=Luminance[index]; min=Min(min,lum);max=Max(max,lum);
            }
            if(ok && max-min<.062f){map[j]|=RegionKind.Clear;ClearCount++;}
        }
    }
}
