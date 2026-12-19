using Oblivious.Core;
using System.Numerics;
using V=System.Numerics.Vector2;
using M=System.Numerics.Matrix3x2;
using static System.MathF;

namespace Oblivious;

internal sealed partial class LandscapePainter
{
    private void Head()
    {
        d.Transform=Translate(4,-91-breath)*body;
        Shade("M -7 -21 L 7 -16 L 8 -6 L 15 -2 Q 9 5 -12 3 L -10 -4 Z",0x8A4937,0xF2AA75,-8,-7,8,-12);
        d.Transform=face;
        if(!clothes.Hood)
        {
            // Hair is attached to a knot. The tip follows the root with a delayed swing.
            float hWind=Motion.Hair;
            float lift=Sin(t*1.75f)*.035f+.048f*Sin(3.14f*t)+.05f*force;
            float sway=.61f*hWind+lift;
            d.Transform=M.CreateRotation(-sway)*Translate(-14,-29)*face;
            Shade("M 2 3 C -5 -4 -19 1 -22 16 C -25 29 -30 30 -32 30 Q -22 34 -15 24 Q -15 28 -19 32 C -6 30 -2 17 -4 11 Q -1 5 2 3 Z",
                0x1E151A,0x75432B,-12,22,-14,-1);
            Fill("M -3 4 Q -11 12 -11 25 Q -17 20 -10 6 Z",0x2D2020);
            Stroke("M -2 2 C -22 -2 -17 19 -30 23 M -3 0 Q -14 -5 -22 12",0xAF7041,1.25f);
            Stroke("M -2 6 Q -13 12 -12 23 Q -12 31 -20 34",0x352020,1.45f);
            Stroke("M -5 0 L -2 6",0xCE3829,3.5f);
            Stroke("M -6 1 L -3 6",0xF7813D,1.2f);
            d.Transform=face;
        }
        // Right-facing profile. The nose and eye move a little as she looks out over the water.
        Shade("M -14 -26 C -13 -47 16 -46 17 -28 L 18 -21 L 22 -15 L 19 -14 L 19 -11 L 18 -10 L 18 -7 Q 19 -3 15 -2 Q 10 -2 2 -6 L -12 -10 Z",
            0xA24B34,0xFFD5A2,-8,-13,20,-17);
        Fill("M 5 -11 Q 13 -7 17 -10 L 16 -6 Q 11 -2 6 -7 Z",0xDF8051,.39f);
        Stroke("M 16 -31 L 18 -21 L 22 -15 L 19 -14 M 18 -8 Q 19 -2 14 -2",0xFFE2AB,1.1f);
        Stroke("M 15 -11 Q 17 -10 19 -11",0x9C4434,1.28f);
        float eyeShift=Motion.Look*1.16f;
        float blink=Motion.Blink;
        float eyeOpen=(1-blink)*(1-.59f*Motion.Squint);
        d.Transform=Translate(.39f*eyeShift,.21f*Motion.LookY)*face;
        if(blink<.99f)
        {
            Oval(13.4f,-20.6f,2.26f,1.36f*eyeOpen,Paint(0xFFF4D5));
            Oval(14.13f+eyeShift*.72f,-20.61f+.58f*Motion.LookY,1.24f,1.25f*eyeOpen,Paint(0x24191D));
        }
        float lid=-19.7f-2.66f*eyeOpen;
        Line(10,-20,12.56f,lid,Paint(0x2B1919),1.25f);
        Line(12.56f,lid,16.5f,-20.41f-.57f*eyeOpen,Paint(0x2B1919),1.35f);
        Line(16.4f,-20.41f-.57f*eyeOpen,17.36f,-21.3f-.75f*eyeOpen,Paint(0x2B1919),1.1f);
        d.Transform=Translate(.32f*eyeShift,1.5f*Motion.Squint-.52f*Motion.LookY)*face;
        Stroke("M 9 -24 Q 13 -27 16 -25",0x61352A,1.4f);
        d.Transform=face;
        Shade("M 17 -32 Q 7 -34 1 -20 L -1 -12 Q -5 -8 -6 -2 C -20 -4 -24 -22 -19 -34 C -14 -46 4 -51 14 -41 Q 20 -36 17 -32 Z",
            0x201921,0x77432C,-11,-11,4,-44);
        Fill("M -16 -31 Q 2 -43 10 -38 Q -1 -31 -2 -12 Q -19 -16 -16 -31 Z",0x321F1C,.69f);
        Stroke("M -17 -28 Q -2 -32 11 -41 M -13 -16 Q -3 -20 1 -32 M 4 -43 L 16 -35",0x955635,1.15f,.88f);
        Stroke("M -8 -44 C 2 -48 13 -43 16 -38 Q 21 -36 20 -27",0xF9B975,1.4f);
        Stroke("M 5 -36 Q 1 -23 5 -16 M 2 -24 C -1 -20 3 -15 4 -11",0x392323,1.63f);
        Oval(-1,-16,3.6f,4.56f,Paint(0xD78456),-.28f);
        Stroke("M -2 -17 Q 1 -21 1 -15",0xA44B36,1.2f);
        Dot(0,-12.2f,1.28f,Paint(0xFFE49B));

        if(clothes.Hood)
        {
            Shade("M 25 -33 Q 10 -43 1 -24 Q -3 -12 9 1 L -5 12 L -26 6 Q -32 -1 -25 -16 C -28 -45 1 -64 23 -43 Z",
                0x984722,0xF5B228,-24,-19,11,-40);
            Fill("M -21 -26 Q -11 -43 9 -41 Q -12 -33 -15 -15 L -4 -5 L -15 1 Z",0xDC7912);
            Stroke("M -17 -41 Q 5 -59 24 -40 L 25 -33 Q 13 -43 4 -31",0xFFF0A1,2.8f);
            Stroke("M 21 -35 C -2 -39 -1 -10 9 1 L 14 4",0x622D1E,3.2f);
        }
        else if(clothes.SunHat && Motion.HatSize>.001f)
        {
            d.Transform=Motion.Hat*body;
            Shade("M -19 -37 Q -18 -49 -11 -51 L 11 -52 Q 18 -51 20 -36 L 20 -31 L -17 -26 Z",
                0x9C6631,0xFFE2A4,-17,-29,14,-50);
            Fill("M -18 -35 L 19 -40 L 21 -34 L -17 -30 Z",0x48372E);
            Shade("M -38 -22 Q -28 -31 -7 -32 L 16 -36 Q 39 -42 46 -33 Q 20 -34 -12 -22 Q -34 -16 -38 -22 Z",
                0xA16A31,0xFFE297,-23,-18,19,-36);
            Stroke("M -38 -23 Q -27 -31 14 -36 Q 40 -42 46 -33",0xFFF2BB,1.84f);
        }
        else if(Down || clothes.SnowBoots)
        {
            Shade("M -21 -28 Q -23 -48 -13 -53 C 0 -60 16 -53 20 -34 L 3 -32 L -17 -23 Z",0x162641,0x596F8C,-16,-24,14,-50);
            for(int i=0;i<6;i++)
                Line(-17+i*5,-33-i,-12+i*5,-49,Paint(0x8495B2,.54f),1.28f);
            Shade("M -23 -27 Q -9 -36 21 -40 L 23 -33 Q -2 -30 -19 -18 Z",0x1B2941,0x4B6083,-16,-25,11,-36);
            Stroke("M -19 -42 Q -12 -58 3 -54 Q 15 -52 20 -39 L 23 -34",0xDFCFB1,1.37f);
            Dot(-12,-52,6.8f,Paint(0x203046));
            Dot(-9,-55,3.7f,Paint(0x596C8A));
            if(sky.Snow) Stroke("M -20 -38 Q -13 -56 -5 -54 L 9 -51",0xF1F7FF,3.1f);
        }
        d.Transform=body;
        if(clothes.Layer==Clothing.Jacket && !clothes.Hood)
        {
            Shade("M -9 -102 L 16 -99 L 17 -88 Q -1 -90 -13 -94 Z",0x996746,0xE5D4AF,-10,-92,12,-98);
            Stroke("M -8 -100 L 15 -98",0xFFF3C9,2.11f);
        }
    }

    private void ScarfWrap()
    {
        d.Transform=Translate(0,-breath)*body;
        Shade("M -24 -103 Q -5 -109 19 -98 L 23 -91 Q 14 -86 -1 -90 Q -12 -92 -24 -89 L -28 -96 Z",
            0x8B1320,0xEE4931,-4,-89,-4,-102);
        Stroke("M -24 -102 C -8 -109 9 -99 19 -99",0xFFAC65,2.34f);
        Stroke("M -18 -95 Q -9 -98 17 -92",0x8D1B27,1.75f);
    }
    private void ScarfTail(bool foreground)
    {
        // A ribbon of fixed-length links. Distal links have a delayed response and follow gravity.
        d.Transform=Translate(-13,-95-breath)*body;
        float across=Motion.ScarfBend;
        V p=new(-3,0),other=new(-4,5);
        for(int i=0;i<18;i++)
        {
            float f=(i+.5f)/18;
            float a=field.Gust(.37f+.71f*f);
            float horizontal=(across*2.15f-.39f*(1-Smooth((across+.06f)*4)))*a-.72f*(1-f)*(1-f);
            float vertical=.94f-Abs(across)*1.25f*field.Gust(f)+.36f*depth;
            float theta=Atan2(vertical,horizontal)+(.15f+.35f*field.Power)*Sin(3.3f*t-10*f)+.18f*Cos(1.8f*t-4*f);
            var q=p+Rot(theta,4.25f);
            var next=other+Rot(theta+.22f*Sin(f*4.3f+.7f),3.05f);
            // The first links never change depth. Only the loose end may come forward.
            if(foreground != (Motion.TailInFront && i>=6)) {p=q;other=next;continue;}
            float sw=Sin(t*2.27f-f*5.4f);
            d.DrawLine(other,next,Paint(0x9B2330),6.6f,round);
            var shade=Paint(Blend(0xB11529,0xF04829,.57f+.34f*sw));
            d.DrawLine(p,q,shade,8.7f+sw*1.2f,round);
            var norm=Rot(theta-PI*.5f,2.49f);
            d.DrawLine(p+norm,q+norm,Paint(0xFF8D52,.88f),1.42f,round);
            if(i is 14 or 16) d.DrawLine(q-norm*1.5f,q+norm*1.5f,Paint(0xFFBC7C),1.53f);
            if(i==17)
                for(int j=-2;j<=2;j++)
                {
                    V start=q+norm*(j*.65f);
                    d.DrawLine(start,start+Rot(theta+j*.15f,5+Sin(j)),shade,1.2f,round);
                }
            p=q;other=next;
        }
    }
    private M Parasol()
    {
        V grip=Motion.UmbrellaGrip;
        float lean=Motion.UmbrellaTilt;
        return M.CreateRotation(lean)*M.CreateTranslation(grip)*body;
    }
    private void Umbrella()
    {
        var frame=Parasol();
        float extend=Motion.Shaft,unfold=Motion.Canopy;
        float top=-153*extend;
        float half=extend*(8.1f+73.9f*unfold);
        // The rib length stays constant as the runner closes. Only the telescoping staff shortens.
        float drop=extend*Sqrt(Max(1,92*92-Pow(8.1f+73.9f*unfold,2)));
        d.Transform=frame;
        var metal=Paint(0x1D2A39,Min(1,extend*4));
        Line(0,top-4*extend,0,9*extend,metal,4.1f);
        Line(1,top+drop*.45f,1,-4*extend,Paint(0xE8D7BF,extend),1.42f);
        V last=new(0,9*extend);
        for(int j=1;j<=8;j++)
        {
            V q=new((-5.5f+5.5f*Cos(PI*j/8))*extend,(9+5.6f*Sin(PI*j/8))*extend);
            d.DrawLine(last,q,metal,4.2f,round);
            last=q;
        }
        if(extend<.025f)return;
        float alpha=Min(1,extend*3.5f);
        float runner=top+drop*(1.5f-.39f*unfold);
        Line(0,runner,-half*.5f,top+drop*.36f,metal,1.24f);
        Line(0,runner,half*.5f,top+drop*.36f,metal,1.24f);
        // Each gore has an independent rib. A Bézier arc rounds the canopy when open.
        void Triangle(V a,V b,V c,int color)
        {
            V u=b-a,v=c-a;
            d.Transform=new M(u.X,u.Y,v.X,v.Y,a.X,a.Y)*frame;
            Fill("M 0 0 L 1 0 L 0 1 Z",color,alpha);
        }
        V Rib(float x,float p)
        {
            float a=p*PI*.5f;
            float width=float.Lerp(p,Sin(a),unfold*.74f);
            float y=float.Lerp(p,1-Cos(a),unfold*.78f);
            return new V(half*x*width,top+drop*y+(1-x*x)*3.1f*unfold*p);
        }
        ReadOnlySpan<float> ribs=[-1f,-.60f,0,.59f,1];
        ReadOnlySpan<int> shade=[0xB33820,0xEF621B,0xFFB83E,0xFF8B23];
        const int steps=8;
        for(int panel=0;panel<4;panel++)
        {
            float l=ribs[panel],r=ribs[panel+1];
            for(int j=0;j<steps;j++)
            {
                float p=(float)j/steps,q=(j+1f)/steps;
                V a=Rib(l,p),b=Rib(r,p),c=Rib(r,q),e=Rib(l,q);
                int tone=Blend(shade[panel],0x8F2C20,(1-unfold)*.27f+p*.115f);
                if(j>0)Triangle(a,b,c,tone);
                Triangle(a,c,e,tone);
                d.Transform=frame;
                // Cover antialiased internal seams without creating per-frame path objects.
                d.DrawLine(a,c,Paint(tone,alpha),.97f,round);
                d.DrawLine(e,c,Paint(tone,alpha),.93f,round);
                d.DrawLine(a,e,Paint(0xFFE0A0,.86f*alpha),1.39f,round);
                if(panel==3)d.DrawLine(b,c,Paint(0xFFE0A0,alpha),1.49f,round);
            }
        }
        Line(0,top-4*extend,0,top,metal,3.36f);
        if(!still && unfold>.9f)
        {
            for(int i=-1;i<=1;i+=2)
            {
                float p=Frac(t*1.3f+i*.21f);
                float x=i*half,y=top+drop+p*p*205;
                Line(x+18*side*p,y,x+19*side*p,y+4,Paint(0xC6E9FF,.85f),1.32f);
            }
        }
    }
    private void SnowDust()
    {
        d.Transform=body;
        float since=Motion.DustAge;
        for(int i=0;i<13;i++)
        {
            float a=Random1(i+48);
            float x=6+11*Random1(i+120);
            float y=-90.8f-breath-1.58f*Random1(i+21);
            float amount=Smooth((Motion.SnowLoad-.6f*a)/.4f);
            Dot(x,y,.72f+Random1(i+884),Paint(0xFAFDFF,amount));
            // Detach particles only after a real hand/shoulder contact, then let them fall.
            float age=since-a*.14f;
            if(age<0 || age>.86f || Motion.BrushCount==0)continue;
            V start=Motion.DustOrigin;
            float fallX=start.X+(.5f-a)*7+(25+29*a+side*49)*age;
            float fallY=start.Y-(7+36*Random1(i+401))*age+115*age*age;
            Dot(fallX,fallY,.72f+1.15f*a,Paint(0xF6FDFF,1-Smooth((age-.34f)/.52f)));
        }
    }
    private void ColdBreath()
    {
        if(sky.Temperature>3 || still) return;
        d.Transform=face;
        float cycle=Motion.Exhale;
        for(int i=0;i<3;i++)
        {
            float p=cycle-i*.062f;
            if(p>0 && p<.64f)
                Glow(22+p*(43+side*48),-11-p*20,4+27*p,3+17*p,0xF2FCFF,Window(p,0,.64f,.28f)*.205f);
        }
    }
}
