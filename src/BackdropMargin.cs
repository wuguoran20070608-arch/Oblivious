using System.Numerics;
using Oblivious.Core;
using static System.MathF;

namespace Oblivious;

// The weather controls need overscan on very short panoramas. Build an ambient
// colour field from the photograph already lit for this weather. No other image,
// mirrored landmarks, scaled railings, stars or extra light sources enter the margin.
internal static class BackdropMargin
{
    private static float Feather(float f)
    {
        f=Math.Clamp(f,0,1);
        return f*f*(3-2*f);
    }
    private static byte Channel(float f)=>(byte)Math.Clamp(f+.5f,0,255);
    private static void Write(byte[] p,int i,Vector3 color,float amount)
    {
        if(amount<1)
            color=Vector3.Lerp(new Vector3(p[i],p[i+1],p[i+2]),color,amount);
        p[i]=Channel(color.X);p[i+1]=Channel(color.Y);p[i+2]=Channel(color.Z);p[i+3]=255;
    }

    public static void Apply(ref byte[] p,int w,ref int h,StagePlan plan,CancellationToken ct)
    {
        // Sample at low resolution and interpolate. A wide separable average removes
        // the direction of branches along the top and of parapets behind the text.
        int seam=(int)Ceiling(ArtFrame.Seam*w),edge=(int)Ceiling(.154f*w),radius=Math.Max(4,h/10);
        var rows=new Vector3[h+1];
        for(int y=0;y<h;y++)
        {
            int j=4*y*w;
            Vector3 sum=default;
            for(int x=0;x<edge;x+=3,j+=12)sum+=new Vector3(p[j],p[j+1],p[j+2]);
            rows[y+1]=rows[y]+sum/((edge+2)/3);
        }
        var avg=new Vector3[h+1];
        for(int y=0;y<h;y++)
        {
            int l=Math.Max(0,y-radius),r=Math.Min(h,y+radius+1);
            avg[y+1]=avg[y]+(rows[r]-rows[l])/(r-l);
        }
        for(int y=0;y<h;y++)
        {
            int a=Math.Max(0,y-radius),b=Math.Min(h,y+radius+1);
            var nearby=(avg[b]-avg[a])/(b-a);
            int c=Math.Max(0,y-3*radius),d=Math.Min(h,y+3*radius+1);
            var far=(avg[d]-avg[c])/(d-c)*.78f;
            for(int x=0;x<edge;x++)
            {
                float fade=Feather((edge-x)/(float)(edge-seam));
                var color=x>=seam?nearby:Vector3.Lerp(far,nearby,Feather((float)x/seam));
                Write(p,(y*w+x)*4,color,fade);
            }
        }
        if(!plan.NeedsTopMargin())return;
        ct.ThrowIfCancellationRequested();
        int pad=(int)Ceiling(h*.32f);
        var expanded=new byte[4*w*(h+pad)];
        Buffer.BlockCopy(p,0,expanded,4*w*pad,p.Length);
        var cols=new Vector3[w+1];
        int sample=Math.Max(3,h/32);
        // Keep even a small finial intact. Soften the rest of the seam more
        // gradually under overhanging branches than in uninterrupted sky.
        int upper=(int)(h*Math.Clamp((plan.Top-1)*.01f,.005f,.083f));
        for(int x=0;x<w;x++)
        {
            Vector3 sum=default;
            for(int y=0;y<sample;y++)
            {
                int j=(y*w+x)*4;
                sum+=new Vector3(p[j],p[j+1],p[j+2]);
            }
            cols[x+1]=cols[x]+sum/sample;
        }
        var smooth=new Vector3[w+1];
        for(int x=0;x<w;x++)
        {
            int a=Math.Max(0,x-radius),b=Math.Min(w,x+radius+1);
            smooth[x+1]=smooth[x]+(cols[b]-cols[a])/(b-a);
        }
        var above=new Vector3[w];
        for(int x=0;x<w;x++)
        {
            int a=Math.Max(0,x-radius),b=Math.Min(w,x+radius+1);
            above[x]=(smooth[b]-smooth[a])/(b-a);
            // Use a soft continuation on the uppermost leaves, well clear of the main focal area.
            for(int y=0;y<upper;y++)
                Write(expanded,((pad+y)*w+x)*4,above[x],Feather(1-(float)y/upper));
        }
        for(int y=0;y<pad;y++)
        {
            float value=.91f+.09f*y/pad;
            for(int x=0;x<w;x++)
                Write(expanded,(y*w+x)*4,above[x]*value,1);
        }
        p=expanded;h+=pad;
    }
}
