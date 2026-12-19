using Oblivious.Core;
using System.Numerics;
using V=System.Numerics.Vector2;
using M=System.Numerics.Matrix3x2;
using static System.MathF;

namespace Oblivious;

internal sealed partial class LandscapePainter
{
    private void CoatBody()
    {
        d.Transform=body;
        var f=fabric;
        // Belt and hips are partially visible under the two summer tops.
        Shade("M -20 -25 Q -2 -30 18 -22 L 23 -6 L 13 6 L -19 2 Z",pants.Deep,pants.Base,-18,-8,21,-6);
        Stroke("M -18 -21 Q 1 -16 17 -21",0x483121,4);
        d.Transform=M.CreateScale(Down?1.11f:1,1+breath*.0102f)*body;
        if(Coat)
        {
            string shell=Down ?
                "M -13 -94 Q 2 -100 17 -93 C 22 -85 24 -75 24 -62 L 23 -45 L 26 -33 L 24 -26 L 27 -10 L 26 -1 L 29 19 Q 5 26 -30 19 L -26 0 L -27 -17 L -25 -26 L -28 -38 L -24 -52 L -25 -75 Q -24 -91 -13 -94 Z" :
                "M -16 -93 Q 7 -99 17 -91 L 25 -67 L 21 -44 L 23 -40 L 21 -23 L 25 -13 L 24 -6 L 26 4 Q 4 10 -27 4 L -24 -7 L -27 -12 L -23 -29 L -26 -56 L -23 -78 Q -24 -88 -16 -93 Z";
            Shade(shell,f.Deep,f.Lit,-20,-58,24,-62);
            Fill("M -15 -84 L 17 -88 L 23 -68 L 15 -51 L 21 -43 L 18 -12 L -11 -3 L -23 -36 Z",f.Base,.71f);
            Fill("M 4 -89 Q 17 -69 21 -59 L 16 -37 L 19 -20 L 8 -27 L 15 -39 L -5 -57 Z",f.Lit,.62f);
            Fill("M 19 -24 L -5 -3 L 13 -11 L 22 -6 L 19 -17 L 25 -13 Z M -21 -23 L 12 -5 L -17 -12 Z",f.Deep,.49f);
            Stroke("M 17 -89 Q 27 -69 23 -57 L 21 -47 L 23 -40 L 21 -27 L 24 -13",f.Edge,1.67f);
            Stroke("M 14 -89 Q 21 -68 18 -47 L 18 -33 L 21 2",f.Deep,1.32f,.82f);
            if(Down)
            {
                for(int j=0;j<6;j++)
                {
                    d.Transform=Translate(0,j*15-73)*body;
                    Stroke("M -25 0 Q -3 6 24 0",f.Deep,2.1f,.67f);
                    Stroke("M 2 1 Q 12 3 22 -1",f.Edge,1.44f,.79f);
                }
            }
            float hem=Down?18:2;
            d.Transform=M.CreateScale(Down?1.15f:1,1)*M.CreateRotation(-flutter*.092f)*Translate(flutter*3,hem)*body;
            Shade("M -26 -10 L 23 -10 L 26 1 Q 4 7 -28 3 Z",f.Deep,f.Lit,-26,0,23,-2);
            Stroke("M -27 2 Q 7 6 26 1",f.Deep,1.7f);
            Stroke("M -12 0 Q 5 3 22 0",f.Lit,1.2f);
            d.Transform=body;
            // Folded hood and high collar.
            Shade("M 13 -96 L 3 -103 Q -12 -109 -25 -101 L -34 -95 L -28 -87 L -31 -82 L -21 -76 Q -10 -74 6 -89 L 16 -91 Z",
                f.Deep,f.Lit,-25,-80,0,-102);
            Fill("M -30 -94 Q -17 -85 -4 -98 L -11 -86 L -23 -83 Z",f.Deep,.59f);
            Stroke("M -30 -94 Q -20 -103 0 -101",Down?0xE9C28E:f.Edge,Down?5:2);
            Stroke("M -27 -85 Q -11 -86 1 -96",f.Lit,1.5f);
        }
        else
        {
            Shade(Shorts ?
                "M -7 -97 Q 8 -94 14 -90 Q 28 -77 23 -60 L 17 -35 L 22 -17 L 19 -7 Q -5 -6 -25 -11 L -21 -26 L -23 -49 L -24 -78 Q -23 -92 -7 -97 Z" :
                "M -6 -99 L 17 -96 L 19 -88 Q 27 -70 24 -63 L 19 -44 L 21 -34 L 18 -21 Q 2 -17 -20 -23 L -17 -31 L -21 -37 L -21 -81 Z",
                f.Deep,f.Lit,-20,-48,20,-52);
            Fill("M 1 -84 Q 21 -77 23 -59 L 16 -39 L 21 -34 L -9 -25 L 1 -52 Z",f.Base,.68f);
            Fill("M -15 -58 L 19 -36 L 9 -29 Z M 0 -29 L 21 -35 L 20 -29 Z",f.Deep,.47f);
            Stroke("M 15 -89 Q 23 -73 23 -61 L 18 -40 L 20 -34 M 1 -25 L 18 -35",f.Edge,1.4f);
            if(!Shorts) Fill("M -12 -95 L -9 -102 L 16 -99 L 20 -87 Q 2 -96 -8 -89 Z",f.Lit);
            else
            {
                d.Transform=M.CreateRotation(-.07f*flutter)*Translate(3*flutter,0)*body;
                Fill("M -21 -24 L 18 -17 L 22 -8 Q -6 -5 -26 -11 Z",f.Base);
                Stroke("M -23 -13 Q -9 -7 21 -11",f.Deep,1.44f,.8f);
            }
        }
    }

    private void Pack()
    {
        d.Transform=M.CreateRotation(.019f*breath+.065f*Motion.PackShift)*Translate(-25+2.4f*Motion.PackShift,-65-.55f*breath+1.37f*Motion.PackShift)*body;
        Stroke("M -6 -3 Q 5 -33 21 -26 Q 37 -24 32 15 L 10 31",0x392927,7);
        Stroke("M -6 -4 Q 5 -33 21 -27 Q 37 -24 32 15 L 10 31",0xA57442,4.4f);
        Stroke("M 3 -17 Q 15 -33 27 -24",0xEAC386,1.3f);
        Stroke("M -14 -8 Q -13 -19 -4 -14 L 1 -5",0x3F312C,3);
        Shade("M 7 -9 C 13 -6 16 27 11 41 L -11 46 Q -28 45 -28 37 L -28 1 Q -25 -12 -12 -10 Z",
            0x0D222A,0x318284,-29,12,12,7);
        Fill("M -8 -3 L 5 -5 L 5 36 L -17 40 L -12 24 Z",0x277175);
        Fill("M -26 38 Q 1 44 12 35 L 11 42 Q -11 49 -26 42 Z",0x563B2C);
        Stroke("M -25 39 Q -10 44 11 38",0xBD8A4C,1.8f);
        Fill("M 11 13 L 15 15 L 15 33 L 6 35 L 4 15 Z",0x153D42);
        Stroke("M 5 20 L 14 19",0x8AB4A1,1.8f);
        Stroke("M -23 4 L -21 36 L -10 39 M 4 1 L 5 38",0x7BB2A3,1.2f,.7f);
        Shade("M -30 0 Q -24 -13 -14 -13 L 3 -12 Q 10 -11 9 -5 Q -2 -5 -1 9 L -6 15 L -25 12 Q -32 10 -30 0 Z",
            0x84643F,0xE4BB7C,-25,12,-2,-10);
        Stroke("M -28 7 L -25 10 L -7 12 Q -1 7 0 0",0xF0CE95,1.4f);
        Stroke("M -14 10 L -15 29",0x472C1E,5.5f);
        Stroke("M -14 10 L -15 29",0x96653B,3);
        d.DrawRoundedRectangle(-18,13,7.5f,7,1.1f,1.1f,Paint(0xFFDA9A),1.8f);
        Stroke("M -27 22 Q -14 25 -4 22",0x0F2D31,2,.86f);
        Line(-26,42,-26+4.8f*flutter,53,Paint(0x463328),2.4f);
        if(clothes.SnowBoots)
        {
            Stroke("M -24 -9 Q -15 -14 2 -11",0xEFF8FF,3.1f,.93f);
            Dot(-19,-9,2,Paint(0xFFFFFF));
        }
    }

    private void Arm(bool near)
    {
        var pose=near?Motion.Near:Motion.Far;
        var (shoulder,elbow,wrist,angle,curl)=pose;
        var f=fabric;
        int skin=near?0xD6845A:0xA55234;
        int lightSkin=near?0xFFD6A3:0xF6AF71;
        d.Transform=Between(shoulder,elbow,48,Down?1.24f:1)*body;
        if(Shorts&&!Coat)
        {
            Shade("M -8 10 L 9 11 L 7 49 Q 0 57 -6 48 Z",skin,lightSkin,-7,24,8,29);
            Shade("M -13 3 C -14 -14 7 -17 12 -2 L 14 23 Q 0 19 -12 23 Z",f.Deep,f.Lit,-14,12,13,6);
            Fill("M -10 9 L 7 2 L -8 14 Z",f.Base);
            Stroke("M -11 20 Q 1 16 13 20",f.Edge,1.48f);
        }
        else
        {
            Shade("M -12 2 C -13 -12 7 -16 11 -2 L 13 15 L 10 24 L 13 35 L 10 40 L 10 49 Q 0 58 -10 49 L -12 33 L -10 28 L -13 17 Z",
                f.Deep,near?f.Lit:f.Base,-11,17,11,13);
            Fill("M -11 15 L 7 7 L -4 22 Z M -7 27 L 9 22 L 6 30 L -8 43 Z",f.Deep,.52f);
            Stroke("M -3 -9 Q 10 -12 11 5 L 12 17 L 8 25 L 11 35 M -1 29 L 10 24",f.Edge,1.7f,.8f);
            if(Down) Stroke("M -12 14 Q 0 17 12 13 M -12 33 Q 0 37 12 33",f.Deep,1.7f);
            if(!Coat)
            {
                Fill("M -12 35 L 12 35 L 12 47 Q 0 50 -12 46 Z",f.Lit);
                Stroke("M -11 39 L 11 38 M -10 46 L 11 47",f.Base,1.8f);
            }
        }

        d.Transform=Between(elbow,wrist,42,Down?1.17f:1)*body;
        if(!Coat)
        {
            Shade("M -7 0 Q -5 -6 6 -4 L 7 7 L 4 42 L -4 42 L -7 17 Z",skin,lightSkin,-6,17,7,14);
            Stroke("M 6 4 L 3 35",0xFFE2B4,1.07f);
            if(near) Stroke("M -4 36 L 4 36",0x27333A,3.4f);
        }
        else
        {
            Shade("M -11 -2 Q -2 -6 10 -2 L 10 9 L 8 13 L 10 25 L 8 30 L 8 40 L -8 40 L -10 31 L -8 25 L -11 16 Z",
                f.Deep,near?f.Lit:f.Base,-10,9,11,16);
            Fill("M -9 6 L 8 12 L -8 15 Z M 8 24 L -8 34 L -6 29 Z",f.Deep,.58f);
            Stroke("M 8 2 L 8 9 L 6 14 L 9 25 M -6 24 L 7 21",f.Edge,1.4f,.85f);
            if(Down) Stroke("M -11 17 Q 0 21 9 17",f.Deep,1.4f);
            Fill("M -9 35 Q 0 37 8 35 L 8 41 L -8 41 Z",f.Deep,.9f);
        }
        // Articulated thumb, palm and finger tips use the same contact point as the prop.
        d.Transform=M.CreateRotation(angle)*M.CreateTranslation(wrist)*body;
        float palm=clothes.Gloves?6.7f:5.15f;
        int baseColor=clothes.Gloves?0x20354B:skin;
        int accent=clothes.Gloves?0x51647C:lightSkin;
        bool holdingPole=!near && clothes.HasUmbrella;
        float travel=holdingPole?-2.1f*curl:0;
        Oval(0,3+travel,palm,7.31f-.76f*curl,Paint(baseColor));
        Oval(-.53f,2.76f+travel,palm-.9f,6.73f-.96f*curl,Paint(accent));
        if(clothes.Gloves)
        {
            Stroke("M -5 -2 Q 0 1 5 -2 M -5 0 Q 0 3 5 0",0xE6B767,1.42f);
            Oval(-.4f,8-2.1f*curl,5.49f,6.25f-1.56f*curl,Paint(0x354D64));
        }
        else
        {
            for(int i=0;i<4;i++)
            {
                float x=-3.35f+i*2.17f;
                float len=14.82f-Abs(i-1)*1.26f;
                float y=float.Lerp(len,8.4f+(i==1?.65f:0)+travel,curl);
                Line(x,5+travel,x+(.5f-i*.44f)*curl,y,Paint(Blend(accent,baseColor,.26f+i*.095f)),2.41f);
                if(curl>.35f)Line(x-1.2f,6+travel,x+.26f,6.64f+travel,Paint(baseColor,curl*.8f),.8f);
            }
        }
        float thumbSide=near?1:-1;
        Line(thumbSide*(palm-.7f),2+travel,thumbSide*(palm-1.18f-2.95f*curl),7.86f+travel,
            Paint(Blend(baseColor,accent,.73f)),clothes.Gloves?4.7f:3.56f);
    }
}
