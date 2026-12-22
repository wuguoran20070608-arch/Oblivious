using Oblivious.Core;
using static System.MathF;

namespace Oblivious;

// Small suspended red lanterns at Zhuoshui are visible in daylight as well.
// Paint the support and paper once, before relighting. Type 12 later lights
// only the red paper, not the green hillside visible between the pillars.
internal static class BridgeLanterns
{
    public static void Paint(byte[] pixels,int w,int h,StagePlan plan)
    {
        if(w!=2172 || h!=724)return;
        foreach(var lamp in plan.Lamps)
        {
            if(lamp[0]!=12)continue;
            float cx=(lamp[3]+lamp[5])*w*.005f,cy=lamp[4]*h*.01f;
            float rx=Abs(lamp[5]-lamp[3])*w*.005f,ry=lamp[1]*h*.0005f;
            if(rx<1 || ry<1 || rx>8 || ry>8 || cx<12 || cx>w-12 || cy<14 || cy>h-14)continue;
            for(int y=(int)cy-12;y<cy+9;y++)
            for(int x=(int)cx-9;x<cx+9;x++)
            {
                float dx=x+.5f-cx,dy=y+.5f-cy;
                int j=4*(y*w+x);
                void Paint(int r,int g,int b,float opacity)
                {
                    if(opacity<=0)return;
                    float a=Min(opacity,1);
                    pixels[j]=(byte)float.Lerp(pixels[j],b,a);
                    pixels[j+1]=(byte)float.Lerp(pixels[j+1],g,a);
                    pixels[j+2]=(byte)float.Lerp(pixels[j+2],r,a);
                }
                if(dy<0)Paint(40,29,24,1.08f-Abs(dx));
                if(dy>ry && dy<ry+2)Paint(123,46,29,.95f-Abs(dx));
                float u=dx/rx,v=dy/ry;
                float q=u*u+v*v;
                float soft=Max(0,1-q);
                Paint(111+(int)(61*soft),32+(int)(23*soft),23+(int)(14*soft),(1.2f-q)*2.5f);
                if(Abs(dx)<rx*.61f && Abs(Abs(dy)-ry)<.7f)Paint(73,43,22,.81f);
            }
        }
    }
}
