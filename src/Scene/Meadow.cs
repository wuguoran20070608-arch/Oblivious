using Microsoft.Graphics.Canvas;
using Windows.UI;
using V=System.Numerics.Vector2;
using static System.MathF;

namespace Oblivious;

internal sealed partial class LandscapePainter
{
    // The phase of the gusts travels across the foreground. Roots remain fixed on the bank.
    private float Bend(float x,float seed,float delay)
    {
        float lag=x/w*.67f+delay;
        float pulse=field.Gust(lag);
        float lift=Sin(t*1.83f-seed*.09f+lag)+.35f*Sin(3.16f*t-seed*.29f);
        return Clamp(field.Side*pulse+.09f*lift+.16f*field.Power*lift+
            .30f*field.Depth*Sin(t*1.27f-3*lag),-1.24f,1.24f);
    }

    partial void Plants(bool near)
    {
        if (sky.Landscape != null)
        {
            if (near && sky.Flora && !light && sky.Landscape.Plan?.Setting is "forest" or "lake") Pollen();
            return;
        }
        float ax=stage.FootX;
        if (!near)
        {
            Branch();
            for(int j=0;j<(light?5:9);j++)
            {
                float x=ax-h*(.142f+.53f*Random1(j+65));
                float y=stage.FootY+h*(.068f+.041f*Random1(j+75));
                Tuft(x,y,(.064f+.066f*Random1(j+382))*h,12+j,near);
            }
            return;
        }
        for(int j=0;j<(light?10:16);j++)
        {
            float x=j<6 ? ax+h*(.098f+.242f*Random1(212+j)) : ax-h*(.13f+.82f*Random1(j+59));
            if(j<6 && x>stage.ShoreX-.045f*stage.BankWidth) continue;
            Tuft(x,h*(1.019f+.027f*Random1(j+441)),h*(.098f+.092f*Random1(j+9)),112+j,near);
        }
        // The nearest plants on the right bank create a second depth scale.
        for(int j=0;j<(light?4:7);j++)
        {
            float height=(.13f+.108f*Random1(j+5))*h;
            float x=w-h*(.33f*Random1(j+100)+.006f);
            Tuft(x,h*1.034f,height,239+j,near);
        }
        if(sky.Flora && !light) Pollen();
    }
    private void Tuft(float cx,float cy,float height,int seed,bool front)
    {
        float sc=Clamp(h/265f,.74f,1.8f);
        float cold=Clamp((11-(float)sky.Temperature)/12f,0,1);
        if(sky.Snow) { cold=1;height*=.72f; }
        float bend=Bend(cx,seed,.21f+.11f*Random1(seed));
        int dusk=Blend(0x173C2D,0x534133,cold), bronze=Blend(0x9CA836,0xC09D6D,cold);
        int dark=sky.Snow?0x697B93:sky.Night?0x0B1C29:sky.Rain?0x143F3D:front?Blend(dusk,0x0E2839,.45f):dusk;
        int high=sky.Snow?0xDCEDFA:sky.Night?0x28405D:sky.Rain?0x497455:sky.Key=="dusk"?0xE9A653:bronze;
        float alpha=front?.98f:.88f;
        var root=Paint(dark,alpha);
        float pack=height*.31f;
        Glow(cx,cy,pack*2.1f,pack*1.2f,dark,.52f);
        for(int i=0;i<(light?6:10);i++)
        {
            int id=seed*19+i;
            float r=Random1(id),q=Random1(id+73);
            float x=cx+(r-.5f)*pack*1.87f,y=cy+q*3;
            float len=height*(.27f+.76f*Random1(id+36));
            float dx=len*((r-.5f)*.78f+.5f*bend+.064f*Sin(id+t*2.4f));
            float dy=-len*(.92f-.22f*Abs(bend)+.105f*depth+.065f*Cos(id+t*1.2f));
            float bx=x+.34f*dx,by=y+.65f*dy,ex=x+dx,ey=y+dy;
            float baseWidth=Min(3.7f,sc*(1.1f+1.81f*q));
            var tip=Paint(Blend(dark,high,.28f+.72f*q),alpha);
            Line(x,y,bx,by,root,baseWidth);
            Line(x+.13f*dx,y+.33f*dy,bx,by,tip,baseWidth*.62f);
            Line(bx,by,ex,ey,tip,baseWidth*.36f);
            if(i%3==1) Oval(bx,by+1,len*.046f,len*.182f,tip,(r-.5f)*1.2f+.4f*bend);
            if(i%5==0 && len>15)
            {
                float dx2=dx*.22f,dy2=dy*.134f;
                var gold=Paint(Blend(high,sky.Snow?0xF3FAFF:sky.Night?0x699CC1:0xFFE09C,.54f),.91f);
                for(int z=0;z<5;z++) Oval(ex+z*dx2/5,ey+z*dy2/5,.60f*sc,1.52f*sc,gold,
                    Atan2(dx2,-dy2)+(z%2==0?.46f:-.46f));
            }
        }
        if(!sky.Flora || (seed%4==0 && !front)) return;
        for(int i=0;i<(light?1:2);i++)
        {
            float r=Random1(seed+193*i);
            float dx=height*(.66f*bend+(r-.5f)*.72f+.05f*Cos(t*2.06f+seed));
            float x=cx+dx,y=cy-height*(.7f+.4f*Random1(43+seed*7+i)-.14f*Abs(bend));
            float radius=Clamp(.069f*height,1.42f,4.85f)*(.72f+r*.51f);
            var stem=Paint(Blend(high,dark,.32f));
            Line(cx,cy,cx+dx*.32f,cy+(y-cy)*.54f,stem,1.08f*sc);
            Line(cx+dx*.32f,cy+(y-cy)*.54f,x,y,stem,.72f*sc);
            int flower=r<.27f ? 0x86ADFF : r<.52f?0xFFD449:0xFFFEED;
            float phase=seed+Sin(t*1.6f+cx)*.2f+bend*.47f;
            var petal=Paint(flower,.98f);
            if(radius>1.18f)
            {
                for(int k=0;k<7;k++)
                {
                    float a=k*Tau/7+phase;
                    Oval(x+Cos(a)*radius*.74f,y+Sin(a)*radius*.47f,radius*.49f,radius*.29f,petal);
                }
            }
            else Dot(x,y,radius,petal);
            Dot(x,y,radius*.44f,Paint(0xF69B25));
        }
    }
    private void Branch()
    {
        // Breezy upper branches enter from outside the frame, behind the controls.
        bool winter=sky.Snow || sky.Temperature<5;
        float scale=Clamp(h/274f,.78f,1.82f);
        float bend=Bend(w,53,.48f);
        for(int i=0;i<4;i++)
        {
            float sx=w+scale*(5+8*i),sy=-8+scale*(8*i);
            float len=scale*(102-i*17+Random1(i+10)*11);
            float angle=.13f+i*.12f+.038f*Sin(t*.95f+i)+.109f*bend;
            for(int j=0;j<8;j++)
            {
                angle+=.026f+.038f*Sin(j*2.34f+i)+bend*.021f;
                float l=len*.133f;
                float nx=sx-Cos(angle)*l,ny=sy+Sin(angle)*l;
                Line(sx,sy,nx,ny,Paint(sky.Night?0x071827:0x342C29),scale*(3.54f-.39f*j));
                for(int k=0;k<2;k++)
                {
                    float r=Random1(i*31+j*12+k*17);
                    float a=angle+(k==0?.81f:-.78f)+.22f*Sin(1.85f*t+7*r)+.22f*bend;
                    float x=nx-Cos(a)*scale*(8+16*r),y=ny+Sin(a)*scale*(8+16*r);
                    Line(nx,ny,x,y,Paint(0x283127),scale*1.14f);
                    if(winter)
                    {
                        // In winter short dark needles fan out from individual points on a twig.
                        for(int m=0;m<(light?3:6);m++)
                        {
                            float jitter=Random1(701+m+19*j+127*k+401*i);
                            float reach=scale*(3+jitter*4.6f);
                            float u=.13f+.72f*jitter;
                            float xx=float.Lerp(nx,x,u),yy=float.Lerp(ny,y,u);
                            float leafAngle=a+(m%2==0?1:-1)*(.32f+.58f*jitter);
                            Line(xx,yy,xx-Cos(leafAngle)*reach,yy+Sin(leafAngle)*reach,
                                Paint(Blend(0x102323,0x456256,r*.69f),.94f),scale*(.78f+.4f*jitter));
                        }
                        if(sky.Snow && k==1) Line(nx,ny-scale,x,y-scale,Paint(0xDCE8FF),2.82f*scale);
                        continue;
                    }
                    int leaf=Blend(0x0B2C27,sky.Night?0x33587D:0x839522,r);
                    Oval(x,y,scale*(4+5*r),scale*(2.4f+2*r),Paint(leaf),-a);
                    Oval(x+scale*3,y+scale*4,scale*(3+4*r),scale*2.45f,Paint(Blend(leaf,0x1A402B,.48f)),-a-.26f);
                    if(!light && r>.44f)
                        Line(x,y,x-scale*5*Cos(a),y+scale*5*Sin(a),Paint(sky.Night?0x4C89B3:0xE7DC77,.6f),scale*.68f);
                    if((sky.Rain || sky.Key=="fog") && j>5 && k==0)
                    {
                        float f=Frac(t*.75f+i*.6f+j*.13f);
                        Dot(x,y+4*scale+Pow(Max(0,(f-.72f)/.28f),2)*h,.9f*scale,C(0xD6F4FF,.7f));
                    }
                }
                sx=nx;sy=ny;
            }
        }
    }

    private void Pollen()
    {
        for(int i=0;i<19;i++)
        {
            var q=Random1(7*i+2);
            float phase=Frac(q+t*(.061f+.021f*Random1(i)));
            float x=w*(.34f+.65f*Frac((float)field.Drift*.034f+q)) + 7*Sin(t+i);
            float y=h*(.95f-.55f*phase)+Sin(t*1.72f+19*i)*4;
            float a=Window(phase,0,1,.32f)*VisibilityAt(x,y);
            if(i%4==0 && sky.Speed>6)
                Oval(x,y,1.72f,.68f,C(i%3==0?0xFFFAD7:0xFFCD87,.78f*a),Cos(t*2+i)*2.4f);
            else Dot(x,y,.52f+.52f*Random1(i+30),C(0xFFFAD0,.64f*a));
        }
    }
}
