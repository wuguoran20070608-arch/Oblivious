using Microsoft.Graphics.Canvas;
using System.Numerics;
using V=System.Numerics.Vector2;
using M=System.Numerics.Matrix3x2;
using static System.MathF;

namespace Oblivious;

internal sealed partial class LandscapePainter
{
    partial void WildlifePass()
    {
        if(sky.Birds && !still)
        {
            // Groups fly in at different times. Each individual alternates wingbeats and gliding.
            float clock=t+4.3f;
            int flock=(int)Floor(clock/23.7f);
            float age=clock-flock*23.7f-Random1(114+flock)*2.5f;
            float duration=11.8f+4*Random1(66+flock);
            float u=age/duration;
            if(u>=0 && u<=1)
            {
                bool towardsRight=sky.Key=="dusk"?sky.Morning:flock%2==0;
                int n=light?2:2+(int)(Random1(flock+7)*3);
                for(int i=0;i<n;i++)
                {
                    int seed=flock*11+i;
                    float shift=.045f*i+.014f*Sin(.89f*t+i);
                    float progress=u-shift;
                    float vp=Smooth((progress-.02f)/.19f)*Smooth((1-progress)/.14f);
                    if(vp<.001f)continue;
                    float x=w*(towardsRight?.285f+.78f*progress:1.065f-.78f*progress);
                    float y=h*(.21f+.09f*Sin(progress*5.2f+flock)+.12f*Random1(seed+144))
                        +4*Sin(1.64f*t+.4f*i);
                    float scale=Clamp(h/300,.76f,1.6f)*(.78f+.56f*Random1(seed+169));
                    vp*=VisibilityAt(x,y);
                    if(sky.Landscape!=null && (sky.Surface==null || !sky.Surface.Footprint(view.U(x),view.V(y),
                        9*scale/view.Width,6*scale/view.Height,Oblivious.Core.RegionKind.Sky)))continue;
                    if(vp>.01f)Bird(x,y,towardsRight,scale,seed,vp);
                }
            }
        }
        if(sky.Butterflies && !still && (sky.Landscape==null || sky.Landscape.Plan?.Setting is "lake" or "forest"))
        {
            for(int i=0;i<(light?1:2);i++)
            {
                float age=Frac((t+4.2f)/(15.77f+i*6.12f)+i*.46f);
                float opacity=Window(age,0,.83f,.105f);
                if(opacity<=0)continue;
                float x=stage.FootX+h*((i==0?-.49f:.3f)+Sin(t*1.34f+i)*.106f+Cos(.73f*t)*.142f);
                float y=h*(.87f-.126f*Sin(3.8f*age)-.037f*Sin(t*1.65f+i*2.73f)-.041f*Sin(t*2.19f+1.76f*i));
                opacity*=VisibilityAt(x,y);
                if(opacity<.003f)continue;
                float beat=Sin(t*26+i*3.7f),s=Clamp(h/252,.75f,1.35f);
                d.Transform=M.CreateScale(s)*M.CreateRotation(.37f*Sin(1.4f*t+i))*M.CreateTranslation(x,y)*world;
                for(int k=-1;k<2;k+=2)
                {
                    float spread=1.35f+1.21f*beat;
                    var col=Paint(i==0?0xFFB528:0xFFEEDB,opacity);
                    Oval(k*spread,-2.03f,spread*.91f+.7f,2.91f,Paint(0x322C28,.9f*opacity),k*.42f);
                    Oval(k*spread,-1.86f,spread*.83f+.32f,2.3f,col,k*.42f);
                    Oval(k*.8f*spread,.85f,spread*.65f+.39f,1.46f,col,k*.21f);
                }
                Line(0,-2,0,1.4f,Paint(0x2F2427,opacity),.83f);
                d.Transform=world;
            }
        }
    }
    private void Bird(float x,float y,bool right,float scale,int seed,float opacity)
    {
        float beat=(13.4f+1.5f*Random1(seed+49))*t+seed*2.723f;
        float flap=Smooth(.66f+Sin(.95f*t+seed*2.32f));
        float angle=Sin(beat)*flap;
        d.Transform=M.CreateScale(right?scale:-scale,scale)*M.CreateRotation(.1f*Sin(t+seed))*M.CreateTranslation(x,y)*world;
        var ink=Paint(sky.Key=="dusk"?0x432231:0x16354C,.88f*opacity);
        Oval(0,0,2.92f,1.02f,ink);
        Dot(2.5f,-.2f,.78f,ink);
        Line(2.4f,-.08f,3.92f,0,ink,.49f);
        Line(-2,0,-4.5f,-.6f,ink,.89f);
        Line(-2,0,-4.25f,.51f,ink,.74f);
        for(int k=-1;k<=1;k+=2)
        {
            float elbow=-1.7f-1.9f*angle*(k==1?1:.83f);
            float wingtip=-2.2f-4.15f*Sin(beat-.61f)*flap;
            float elbowX=k*(3.52f-.6f*Abs(angle))-.38f;
            float tipX=k*(7.96f-2.17f*Abs(angle))-.3f;
            Line(0,0,elbowX,elbow,ink,1.45f);
            Line(elbowX,elbow,tipX,wingtip,ink,.8f);
            Line(elbowX,elbow+.43f,tipX-.98f*k,wingtip+.68f,ink,.49f);
        }
        d.Transform=world;
    }

    partial void Precipitation(bool front)
    {
        if(!sky.Rain && !sky.Snow) return;
        int total=sky.Rain?(int)(190*sky.RainAmount):137;
        if(light)total=total*6/10;
        float scroll=(float)field.Drift;
        float near=(float)field.Near;
        float storm=sky.Key=="storm"?1.22f:1;
        float wet=Clamp(h/275,.83f,1.5f);
        for(int i=0;i<total;i++)
        {
            float z=Random1(i+410);
            if((z>.77f)!=front)continue;
            float rate=sky.Snow?.093f+.118f*z:(.82f+z*1.17f)*storm;
            float fall=t*rate+Random1(57+i);
            float p=Frac(fall);
            int cycle=(int)fall;
            float px=Random1(641+i*9023+cycle*137);
            float sway=sky.Snow? (Sin(t*1.49f+39*i)*6+Cos(t*.67f+i)*8)*wet : 0;
            float drift=scroll*(sky.Snow?78:365)*(.35f+z)*wet;
            float x=Frac(px+(drift+sway)/w)*w;
            float y=(h+52)*p-28;
            float dist=Clamp(1+depth*(p-.52f)*.54f,.72f,1.35f);
            float opacity=(.16f+.84f*VisibilityAt(x,y))*(.27f+.53f*z);
            if(sky.Snow)
            {
                float r=(.59f+z*z*1.43f)*wet*dist;
                if(z>.77f && !light) Glow(x,y,r*2.75f,r*2.75f,0xEDFAFF,opacity*.8f);
                Dot(x,y,r,C(0xF3FBFF,opacity));
            }
            else
            {
                float length=(7+z*12)*wet*dist;
                float horizontal=field.Side*field.Gust(.16f)*(385*(.35f+z)*wet)/((h+52)*rate);
                var c=C(0xD4EDFF,opacity*(front?.59f:.42f));
                Line(x-horizontal*length,y-length,x,y,c,wet*(.51f+.56f*z));
                if(front && !light) Line(x-horizontal*length*.5f,y-length*.5f,x,y,C(0xF2F9FF,.35f*opacity),.77f);
            }
        }
        if(front && sky.Rain && !still)
        {
            for(int k=0;k<16*sky.RainAmount;k++)
            {
                float cycle=t*(1.21f+Random1(k))+k*.32f, v=Frac(cycle);
                if(v>.5f) continue;
                float x=w*(.18f+.47f*Random1((int)cycle*1747+k*41));
                float y=h*(.948f+.059f*Random1((int)cycle+k*211));
                if(sky.Landscape!=null && !(sky.Surface?.Footprint(view.U(x),view.V(y),.004f,.01f,
                        Oblivious.Core.RegionKind.Ground|Oblivious.Core.RegionKind.Water)??false))continue;
                float a=1-2*v;
                for(int j=-1;j<=1;j+=2)
                    Dot(x+(j*7+side*6)*v,y-32*v*(.5f-v),.8f,C(0xDBF4FF,.63f*a));
            }
        }
    }
}
