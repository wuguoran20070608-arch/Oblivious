using System.Numerics;
using static System.MathF;

namespace Oblivious;

// Shenzhen OH Bay. View from the water, so the bearing axis crosses a
// near-circular rim at a small angle. The cabs remain upright at every azimuth.
internal sealed class BayGlory(byte[] rgba,int stride) : WheelFrame(rgba,stride)
{
    internal const int Cabins=28;
    internal const float X=1450,Y=326,Radius=228;
    private static Vector2 Point(float t,float r)
    {
        float a=t*Tau/Cabins;
        return new(X+Sin(a)*r,Y-Cos(a)*r);
    }

    private void Cab(int i)
    {
        var p=Point(i,Radius+11);
        int glass=(i%5) switch { 0=>0x538FAE, 1=>0x488997, 2=>0x7887B7, 3=>0x4686AF,_=>0x6A96B8 };
        int trim=(i%5) switch { 0=>0xBD745F, 1=>0x62A28B, 2=>0x7D87BA, 3=>0xE1AD5D,_=>0x719FB4 };
        void Bar(float x,float y,float length,float thickness,int ink)=>
            Stroke(new(p.X+x-length*.5f,p.Y+y),new(p.X+x+length*.5f,p.Y+y),thickness,ink);
        Bar(0,0,3,15,0x6B808D);
        Bar(0,-.8f,3,13.1f,0xECE9D5);
        Bar(0,-1.2f,4.1f,10.3f,glass);
        Bar(-.2f,-.8f,6,6,0x455D78);
        Bar(-.4f,-3.7f,6,1.6f,0x9BBED7);
        Bar(0,4.3f,8,2.9f,trim);
        Bar(0,5.7f,5,1.1f,0xCDD3D8);
        Bar(0,-6.2f,5,1.3f,0xF5F4ED);
        for(int k=-1;k<=1;k++)
            Stroke(p+new Vector2(k*4.7f,-5.4f),p+new Vector2(k*4.4f,3.5f),.95f,0xE3E7DE);
    }

    private void Frame(bool near)
    {
        int side=near?0x91A7B7:0x7F93A3,face=near?0xE0E4E6:0xBECBD5;
        float x=near?1437:1463,y=near?322:330,bottom=near?602:576;
        for(int sign=-1;sign<=1;sign+=2)
        {
            Vector2 foot=new(x+sign*(near?87:76),bottom);
            Vector2 top=new(x,y+19);
            Stroke(top,foot,21,side);
            Stroke(top-new Vector2(1.5f,0),foot-new Vector2(1.5f,0),16,face);
            Stroke(top-new Vector2(7,0),foot-new Vector2(7,0),2.6f,0xF4F6F1,.86f);
            Stroke(new(foot.X-12,bottom+3),new(foot.X+12,bottom+3),7,0x728190);
            Stroke(new(foot.X-10,bottom),new(foot.X+10,bottom),4,0xDBE1E1);
        }
        for(int j=0;j<=40;j++)
        {
            float half=14+j*.156f;
            Stroke(new(x-half,y-7+j),new(x+half,y-7+j),3,side);
            Stroke(new(x-half+2,y-7+j),new(x+half-5,y-7+j),3,face);
        }
        Stroke(new(x,y),new(x,y+4),33,side);
        Stroke(new(x-.8f,y),new(x-.8f,y+4),30,face);
        Stroke(new(x,y),new(x,y),23,0x718699);
        Stroke(new(x,y),new(x,y),19,0xBEC9D0);
        Stroke(new(x,y),new(x,y),14,0xDDE3E2);
    }

    internal void Render(int height)
    {
        if(!Fits(height))return;
        // The dark substructure rests on the stone apron on the tip of the bay.
        Stroke(new(1344,608),new(1540,600),13,0x61788B,.24f);
        Stroke(new(1381,593),new(1515,593),13,0x75818E);
        Stroke(new(1384,581),new(1516,581),15,0x5B7284);
        Stroke(new(1384,575),new(1516,575),7,0xE7E9E1);
        for(int i=0;i<=10;i++)
        {
            float x=1385+i*12.8f;
            Stroke(new(x,579),new(x,592),1.8f,0xC0CCD4);
        }
        Frame(false);
        for(int n=0;n<Cabins;n++)
        {
            // Separate cable attachment points on the two sides of the axle.
            Stroke(new(1463,330),Point(n+.25f,Radius-3),1,0xE6EAEC,.86f);
            Stroke(new(1437,322),Point(n-.25f,Radius-3),1,0xC9D2D8,.92f);
            for(int k=0;k<5;k++)
            {
                float a=n+k/5f,b=n+(k+1)/5f;
                Stroke(Point(a,Radius),Point(b,Radius),6.5f,0x6E859C);
                Stroke(Point(a,Radius+.5f),Point(b,Radius+.5f),4.6f,0xEDF0ED);
                Stroke(Point(a,Radius-6),Point(b,Radius-6),1.3f,0xD1D9DC);
                Stroke(Point(a,Radius-6),Point(b,Radius),1,0xBFC7CB);
            }
            Stroke(Point(n,Radius),Point(n,Radius+10),6,0xBBC6CC);
            Stroke(Point(n,Radius+1),Point(n,Radius+9),3,0xEEEEEA);
            Cab(n);
        }
        Frame(true);
    }
}
