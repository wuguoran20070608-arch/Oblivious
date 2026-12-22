using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Windows.Graphics.DirectX;
using Oblivious.Core;
using System.Numerics;
using Windows.Foundation;
using Windows.UI;
using V=System.Numerics.Vector2;
using static System.MathF;

namespace Oblivious;

internal sealed partial class LandscapePainter
{
    private readonly Dictionary<int, CanvasRadialGradientBrush> glows=new();
    private CanvasBitmap? cloudSheet;
    private float Flash => sky.Key=="storm" ? Pow(Max(0,Sin(.51f*t+.17f*Sin(.96f*t))),30)*(.59f+.26f*Cos(10*t)):0;
    private void Glow(float x,float y,float rx,float ry,int rgb,float opacity)
    {
        if(opacity<.002f || rx<.01f || ry<.01f) return;
        if(!glows.TryGetValue(rgb,out var brush))
        {
            brush=new CanvasRadialGradientBrush(device,C(rgb),C(rgb,0));
            glows.Add(rgb,brush);
        }
        brush.Center=new V(x,y); brush.RadiusX=rx;brush.RadiusY=ry;brush.Opacity=Min(1,opacity);
        d.FillEllipse(x,y,rx,ry,brush);
    }
    partial void LoadExtras()
    {
        // A tileable value-noise field for actual moving vapour, separate from the painted skyline.
        const int W=448,H=144;
        byte[] pixels=new byte[W*H*4];
        static float Noise(float x,float y,int tiles,int seed)
        {
            int a=(int)x,b=(int)y;
            float u=Smooth(x-a),v=Smooth(y-b);
            int i=a%tiles,j=(a+1)%tiles,k=b*499+seed;
            return float.Lerp(float.Lerp(Random1(i+k),Random1(j+k),u),
                float.Lerp(Random1(i+k+499),Random1(j+k+499),u),v);
        }
        for(int y=0;y<H;y++)
        for(int x=0;x<W;x++)
        {
            float u=(float)x/W,v=(float)y/H;
            float n=0;
            for(int q=0;q<6;q++)
            {
                int size=5<<q;
                n+=(Noise(u*size,v*size*.66f,size,4793+811*q)-.5f)*Pow(.56f,q);
            }
            float edge=Window(v,0,1,.45f);
            byte a=Byte(255*Smooth(n+.48f)*edge);
            int offset=(y*W+x)*4;
            pixels[offset]=a;pixels[offset+1]=Byte(a*.98f);pixels[offset+2]=Byte(a*.94f);pixels[offset+3]=a;
        }
        cloudSheet=CanvasBitmap.CreateFromBytes(device,pixels,W,H,DirectXPixelFormat.B8G8R8A8UIntNormalized,96);
    }
    partial void ReleaseExtras()
    {
        cloudSheet?.Dispose();cloudSheet=null;
        foreach(var brush in glows.Values)brush.Dispose();
        glows.Clear();
    }
    private void Vapour(float tile,float center,float height,float distance,float opacity)
    {
        var b=cloudSheet!;
        float left=tile*(Frac(distance/tile)-1);
        for(float x=left;x<w;x+=tile)
            d.DrawImage(b,new Rect(x,center-height/2,tile,height),b.Bounds,opacity);
    }
    partial void SkyPass()
    {
        if(sky.Landscape!=null) { RegisteredSky(); return; }
        float travel=(float)field.Drift, forward=(float)field.Near;
        float x=stage.LightX,y=stage.LightY;
        float cloudDensity=sky.Key switch {
            "cloud"=>.26f,"cloudnight"=>.146f,"overcast"=>.18f,"storm"=>.115f,
            "fog"=>.24f,"rain"=>.155f,"snow"=>.15f,"night"=>.038f,_=>.11f };
        float breath=Sin(.18f*t);
        float xDrift=1.3f*t+travel*22;
        float heightScale=h*Clamp(1+depth*.1f,.84f,1.2f);
        // Distant layers travel more slowly. An unobtrusive ambient drift remains in calm conditions.
        Vapour(Max(450,w*.74f),h*(.082f+.04f*breath+.04f*Sin(.22f*forward)),heightScale*.64f,
            xDrift+36,cloudDensity);
        if(!light)
            Vapour(Max(420,w*.62f),h*(.24f+.045f*Cos(.12f*t+.21f*forward)),heightScale*.36f,
                275+xDrift*1.37f,cloudDensity*.64f);
        if (sky.Key=="fog" || sky.VisibilityKm<6 || sky.Rain || sky.Snow)
        {
            float strength=sky.Key=="fog"?.48f:Clamp((float)(7-sky.VisibilityKm)/11,.09f,.32f);
            if(sky.Night) strength*=.57f;
            Vapour(Max(430,w*.89f),h*(.55f+.045f*Sin(t*.15f)),h*.42f,
                t*4+travel*45,strength);
            Vapour(Max(330,w*.63f),stage.Horizon-h*(.1f+.025f*Cos(t*.32f)),h*.29f,
                -64+t*3+travel*36,strength*.73f);
            if(sky.Key=="fog") Vapour(Max(390,w*.75f),stage.Horizon+h*.06f,h*.46f,217+t*7+travel*58,.25f);
        }
        if(sky.Key is "day" or "cloud" or "dusk")
        {
            float phase=.5f+.5f*Cos(t*.36f+(float)field.Drift*.42f);
            float cx=w*(.62f+.21f*Sin(.22f*t+xDrift*.002f));
            Glow(cx,h*.38f,w*.28f,h*.51f,0xFFE49E,.08f+.1f*phase);
            Glow(w*.78f+.44f*(cx-w*.68f),h*.49f,w*.17f,h*.38f,0x102949,.12f-.08f*phase);
            if(sky.Key=="dusk") Glow(x,y,h*.41f,h*.36f,0xFFD97A,.09f+.08f*Sin(t*.48f));
        }
        if(sky.Key is "night" or "cloudnight")
        {
            Glow(x,y,h*.27f,h*.22f,0xCCD9FF,.09f+.045f*Sin(t*.97f));
            int count=sky.Key=="night"?(light?22:58):13;
            for(int i=0;i<count;i++)
            {
                float px=(.265f+Random1(i+3)*.72f)*w;
                float py=Random1(i+82)*h*(sky.Key=="night"?.31f:.18f);
                if(VisibilityAt(px,py)<.52f || Abs(px-x)<.13f*h && Abs(py-y)<.13f*h)continue;
                float power=Pow(.5f+.5f*Cos(t*(1+1.6f*Random1(86+i))+i*23.1f),2);
                float radius=.5f+Random1(i+43)*.68f;
                Dot(px,py,radius,C(0xF4F8FF,.23f+power*.71f));
                if(power>.32f && !light) Glow(px,py,radius*4,radius*4,0xCCEAFF,power*.48f);
            }
            float imgWidth=Max(w,h*3),imgHeight=imgWidth/3;
            float cabinX=w*.5f+imgWidth*(sky.Key=="night"?.423f:.408f);
            float cabinY=h*.5f+imgHeight*(sky.Key=="night"?.11f:.132f);
            Glow(cabinX,cabinY,imgHeight*.073f,imgHeight*.047f,0xFFB04F,.21f+.08f*Sin(2.1f*t)+.03f*Sin(t*3.42f));
        }
        if(Flash>.001f)
        {
            Glow(x,Max(y,h*.24f),h*.69f,h*.66f,0xD8C1FF,Flash*.41f);
            Glow(x-h*.06f,y+h*.13f,h*.16f,h*.32f,0xF5F2FF,Flash*.38f);
        }
    }

    partial void WaterPass()
    {
        if(sky.Landscape!=null){ RegisteredWater();return; }
        bool paved=false;
        if (paved && !sky.Rain) return;
        float y0=paved?h*.78f:stage.Horizon,dy=h-y0;
        if(dy<=1) return;
        int reflected=sky.Key switch {"dusk"=>0xFFDD75,"night" or "cloudnight"=>0xCADFFF,"storm"=>0xCAB4F5,
            "day" or "cloud"=>0xFCFFE0,_=>0xCAE3ED};
        float dx=(float)field.Drift,dyWind=(float)field.Near;
        int count=paved?0:light?86:238;
        for(int i=0;i<count;i++)
        {
            float z=Frac(Random1(i+903)+dyWind*.066f+t*.014f);
            float edge=Window(z,0,1,.18f);
            float q=Random1(i+73);
            float px=w*Frac(q+(dx*14+(Sin(.48f*t+i*5)*3))*(.48f+1.05f*z)/w);
            float py=y0+dy*z*(.6f+.38f*z);
            if(px<w*.16f || (px>w*.84f && z<.12f)) continue;
            float energy=1+force*1.5f;
            float len=(1.4f+9*Random1(460+i))*(.35f+z)*energy;
            float wave=Sin(t*(1.87f+q*2)+i*16+dx*.14f);
            float opacity=(.023f+.068f*(1+wave))*edge*energy*VisibilityAt(px,py);
            if(i%4==1) Line(px,py,px+len,py+.38f*wave,C(0x143F5B,.86f*opacity),.54f+.74f*z);
            else Line(px,py,px+len,py+.34f*wave,C(reflected,opacity),.42f+.53f*z);
        }
        float center=stage.LightX;
        float reflection=sky.Key switch {
            "night"=>.98f,"day"=>.84f,"dusk"=>1f,"cloudnight"=>.74f,"cloud"=>.7f,"storm"=>.27f+Flash*.48f,_=>.48f};
        for(int i=0;i<(paved?0:light?42:113);i++)
        {
            float z=Random1(2200+i);
            float v=Frac(Random1(i+166)+(float)field.Drift*.029f+t*.021f);
            float px=center+(v-.5f)*w*(.126f+.084f*z)+6*Sin(.44f*t+i);
            float py=y0+dy*z;
            float intensity=Pow(.5f+.5f*Sin(t*(2.8f+Random1(i+649)*3.4f)+i*1.22f),3)*Window(v,0,1,.39f)*reflection;
            float width=1.25f+Random1(2*i)*7*(.56f+z+force*.6f);
            intensity*=VisibilityAt(px,py);
            if(intensity<.018f)continue;
            Oval(px,py,width,.47f+.5f*z,C(reflected,intensity));
            if(!light && intensity>.38f) Glow(px,py,2*width,3.2f,reflected,intensity*.44f);
        }
        if(sky.Rain && !still)
        {
            for(int i=0;i<(light?14:50)*sky.RainAmount;i++)
            {
                float cycle=t*(1.08f+.31f*Random1(i))+i*.3812f;
                int seed=i*113+(int)cycle;
                float a=Frac(cycle);
                float x=w*(.24f+.76f*Random1(seed));
                float z=Random1(seed+3381), y=y0+dy*(.1f+z*.85f);
                float size=(2.2f+z*5.6f)*Sqrt(a);
                d.DrawEllipse(x,y,size,size*(.21f+z*.11f),C(0xBFEDFF,(1-a)*.56f),.63f);
                if(a<.28f) Line(x,y,x+side,y-3*(1-a/.28f),C(0xEDF9FF,.6f),.74f);
            }
        }
    }
}
