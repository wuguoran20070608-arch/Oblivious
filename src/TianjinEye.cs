using System.Numerics;
using static System.MathF;

namespace Oblivious;

// The hub, bridge truss and two rims are registered to the neutral 2172x724
// Yongle Bridge plate. Draw at decode time so weather, atmosphere, zoom,
// antialiasing and transitions are shared with the painted background.
internal sealed class TianjinEye(byte[] rgba,int stride) : WheelFrame(rgba,stride)
{
    internal const int Cabins=48;
    internal const float X=1361,Y=209,Radius=145;
    private static readonly Vector2 Hub=new(X,Y);
    private static Vector2 Polar(float n,float radius)
    {
        float a=n*Tau/Cabins;
        return Hub+new Vector2(Sin(a),-Cos(a))*radius;
    }

    private void Support(bool rear)
    {
        // The two Y frames meet one axle, with their feet at different depths.
        float arm=rear?128:162, rise=rear?64:92,baseY=rear?372:408;
        int main=rear?0xA8B5C6:0xE0E5E6,shadow=rear?0x71849B:0x8998AB;
        for(int side=-1;side<=1;side+=2)
        {
            var root=new Vector2(X+side*arm,baseY);
            var join=new Vector2(X,Y+rise);
            Stroke(root+new Vector2(0,2),join,12,shadow);
            Stroke(root,join,10,main);
            Stroke(root-new Vector2(0,3),join-new Vector2(0,3),1.8f,0xEFF4F1,.85f);
            Stroke(new(root.X-8,baseY),new(root.X+8,baseY),3,shadow);
        }
        Stroke(Hub, new(X,Y+rise),15,shadow);
        Stroke(new(X-1,Y),new(X-1,Y+rise),12,main);
        Stroke(new(X-5,Y),new(X-5,Y+rise),1.5f,0xF5F7F9);
        for(int i=0;i<18;i++)
        {
            float spread=1+i*i*.069f;
            Stroke(new(X-5-spread,Y+rise-16+i),new(X+5+spread,Y+rise-16+i),1.8f,main);
        }
    }

    private void DrawCabin(Vector2 pos)
    {
        Stroke(pos+new Vector2(-1.4f,-.9f),pos+new Vector2(1.4f,-.9f),7.8f,0x45546C);
        Stroke(pos+new Vector2(-1.6f,-1.4f),pos+new Vector2(1.6f,-1.4f),5.6f,0x7396B8);
        Stroke(pos+new Vector2(-2.3f,-3.4f),pos+new Vector2(2.3f,-3.4f),1.5f,0xDBE3EF);
        Stroke(pos+new Vector2(-1.7f,-1.2f),pos+new Vector2(2.4f,-1.2f),2.8f,0x384D66);
        Stroke(pos+new Vector2(-.6f,-2.5f),pos+new Vector2(-.6f,.4f),.65f,0xC2D6DE);
        Stroke(pos+new Vector2(-2.1f,1.8f),pos+new Vector2(2.1f,1.8f),1.5f,0xADD3E6);
    }

    internal void Render(int h)
    {
        if(!Fits(h))return;
        Support(true);
        for(int i=0;i<Cabins;i++)
        {
            Stroke(Hub,Polar(i+.5f,Radius-12),.77f,0xD6E0E3,.88f);
            Stroke(Polar(i,Radius),Polar(i+.5f,Radius-12),1.9f,0xC56D65);
            Stroke(Polar(i+1,Radius),Polar(i+.5f,Radius-12),1.9f,0xC56D65);
            Stroke(Polar(i,Radius),Polar(i,Radius+5),2.5f,0x8495A4);
            foreach(int distance in new[]{0,12})
            {
                for(int j=0;j<3;j++)
                {
                    var a=Polar(i+j/3f,Radius-distance);
                    var b=Polar(i+(j+1)/3f,Radius-distance);
                    Stroke(a,b,3.2f,0x788FA8);
                    Stroke(a,b,1.8f,0xE9F3F7);
                }
            }
        }
        for(int i=0;i<Cabins;i++)DrawCabin(Polar(i,Radius+5));
        Support(false);
        Stroke(new(X-6,Y),new(X+6,Y),11,0x6B809A);
        Stroke(new(X-6,Y-1),new(X+6,Y-1),8,0xDDE7EC);
        Stroke(Hub,Hub,5,0x7D93A4);
    }
}
