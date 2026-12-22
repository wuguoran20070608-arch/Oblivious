using System.Numerics;
using static System.MathF;

namespace Oblivious;

// Draw surveyed wheel parts in source-pixel coordinates. A registered frame is
// validated by its digest and its dimensions before any of these strokes run.
internal abstract class WheelFrame(byte[] rgba,int stride)
{
    protected bool Fits(int h)=>stride==2172 && h==724 && rgba.Length==stride*h*4;

    protected void Stroke(Vector2 a,Vector2 b,float width,int ink,float alpha=1)
    {
        var d=b-a;
        float radius=width*.5f;
        float inverse=1/Max(.001f,d.LengthSquared());
        int left=(int)(Min(a.X,b.X)-radius-1),right=(int)(Max(a.X,b.X)+radius+1);
        int top=(int)(Min(a.Y,b.Y)-radius-1),bottom=(int)(Max(a.Y,b.Y)+radius+1);
        int red=ink>>16,green=(ink>>8)&255,blue=ink&255;
        for(int y=top;y<=bottom;y++)
        for(int x=left;x<=right;x++)
        {
            var pos=new Vector2(x+.5f,y+.5f)-a;
            float t=Math.Clamp(Vector2.Dot(pos,d)*inverse,0,1);
            float cover=alpha*Math.Clamp(radius+.5f-(pos-t*d).Length(),0,1);
            if(cover<=0)continue;
            int offset=4*(stride*y+x);
            rgba[offset]=(byte)float.Lerp(rgba[offset],blue,cover);
            rgba[offset+1]=(byte)float.Lerp(rgba[offset+1],green,cover);
            rgba[offset+2]=(byte)float.Lerp(rgba[offset+2],red,cover);
        }
    }
}
