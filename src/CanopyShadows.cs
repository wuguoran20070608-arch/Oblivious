using Oblivious.Core;
using static System.MathF;

namespace Oblivious;

// A shallow projection of a tree canopy onto its own registered landing.
// Only scenes with a known camera bearing and an authored crown are eligible.
internal static class CanopyShadows
{
    private static float Ease(float f)
    {
        f=Math.Clamp(f,0,1);
        return f*f*(3-2*f);
    }
    public static void Project(SurfaceData map,SunLight sun,CancellationToken ct)
    {
        if(map.Plan.Bearing<0 || map.Plan.Crowns is not {Length:>0} crowns)return;
        const int W=SurfaceData.W,H=SurfaceData.H;
        var shade=new byte[W*H];
        float slope=1/Max(.48f,.34f+sun.Elevation);
        foreach(var tree in crowns)
        {
            ct.ThrowIfCancellationRequested();
            float depth=tree[5]*(1+.36f*sun.Forward);
            for(int y=0;y<H;y++)
            {
                float f=(100*(y+.5f)/H-tree[4])/depth;
                if(f<=0 || f>=1)continue;
                float distance=(.28f+f*.72f)*slope;
                float top=float.Lerp(tree[3],tree[1],f);
                float fade=Ease(f*8)*Ease((1-f)*6);
                for(int x=0;x<W;x++)
                {
                    int k=y*W+x;
                    if(map[k]!=RegionKind.Ground)continue;
                    float source=100*(x+.5f)/W+sun.Side*tree[6]*distance;
                    float edge=Ease((source-tree[0])*.21f)*Ease((tree[2]-source)*.21f);
                    if(edge<=0)continue;
                    int id=SurfaceData.Index(source*.01f,top*.01f);
                    float density=0;
                    int centerX=id%W,centerY=id/W;
                    for(int j=-2;j<=2;j++)
                    for(int i=-2;i<=2;i++)
                    {
                        int at=Math.Clamp(centerY+j,0,H-1)*W+Math.Clamp(centerX+i,0,W-1);
                        if(map[at]!=RegionKind.Canopy)continue;
                        float transmission=Ease((map.Luminance[at]-.11f)*2.2f);
                        density+=(3-Abs(i))*(3-Abs(j))*(1-.82f*transmission);
                    }
                    float occupancy=fade*edge*density/81;
                    shade[k]=(byte)Max(shade[k],Min(255,occupancy*255));
                }
            }
        }
        map.LeafShade=shade;
    }
}
