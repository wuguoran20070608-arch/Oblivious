using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Windows.Foundation;
using Windows.UI;

namespace Oblivious;

// Lettering is part of the registered scene, under the same illumination as the
// stone or plaster. Never apply it to a differently framed or unverified plate.
// Typeset the words, without attempting to imitate an individual's handwriting.
internal static class PlaceLettering
{
    internal const string Monument = "雨花台烈士纪念碑";
    internal const string Academy = "校學官軍軍陸"; // The gate reads right to left.

    internal static void Render(string code, byte[] pixels, int w, int h)
    {
        if(w!=2172 || h!=724)return;
        if(code=="320114")
            Draw(pixels,w,1452,221,31,200,Monument,true,21.5f,Color.FromArgb(255,238,196,112));
        if(code=="430104")
            Draw(pixels,w,1497,290,84,34,"亭晚愛",false,25.5f,Color.FromArgb(255,236,181,91));
        if(code=="430105")
        {
            // Main inscribed panel of the shanmen, between the two relief bands.
            for(int y=503;y<=529;y++)
            for(int x=1325;x<=1440;x++)
            {
                int i=4*(y*w+x), grain=(pixels[i+1]-139)/7;
                pixels[i]=(byte)(77+grain);
                pixels[i+1]=(byte)(104+grain);
                pixels[i+2]=(byte)(163+grain);
            }
            Draw(pixels,w,1326,501,114,30,"寺福開古",false,23,Color.FromArgb(255,244,208,141));
        }
        if(code=="430182")
        {
            Draw(pixels,w,1305,450,184,44,"炭河古城",false,35,Color.FromArgb(255,159,49,34));
            Draw(pixels,w,1226,384,340,32,"TANHE ANCIENT CITY",false,24,Color.FromArgb(255,54,74,70));
            Draw(pixels,w,1224,381,340,32,"TANHE ANCIENT CITY",false,24,Color.FromArgb(255,135,185,185));
        }
        if(code=="510106")
            Draw(pixels,w,1286,279,210,75,"陵永",false,62,Color.FromArgb(255,225,175,86));
        if(code=="510113")
            Draw(pixels,w,1442,460,85,25,"賞櫻閣",false,18.8f,Color.FromArgb(255,252,226,189));
        if(code=="510116")
            Draw(pixels,w,1357,424,202,35,"波臥龍黃",false,28.7f,Color.FromArgb(255,215,166,94));
        if(code=="510117")
        {
            // Pidu, Wangcong shrine. The three glazed characters sit in separate panels.
            foreach(var (x,t) in new[]{(1014,"祠"),(1347,"叢"),(1678,"望")})
            {
                Draw(pixels,w,x+2,422,101,98,t,false,81,Color.FromArgb(255,38,59,65));
                Draw(pixels,w,x,420,101,98,t,false,81,Color.FromArgb(255,26,110,153));
            }
        }
        if(code=="610102")
            Draw(pixels,w,1361,245,233,39,"坊興永",false,31,Color.FromArgb(255,250,223,124));
        if(code=="610103")
        {
            // Yongning Gate, four ranks of twelve arrow windows behind the
            // two ranks of six on the gatehouse. Project 12 painted bays per row.
            ProjectBays(pixels,w,1224,197,326,76,13,12);
            Draw(pixels,w,1363,476,57,16,"門寧永",false,13,Color.FromArgb(255,222,185,96));
        }
        if(code=="610104")
        {
            // The south gallery has six seasonal drums on each side.
            // The two much larger drums on the east face are separate.
            ProjectBays(pixels,w,1103,440,202,47,7,6);
            ProjectBays(pixels,w,1421,440,212,47,7,6);
            string title="地盛武文";
            for(int j=0;j<4;j++)
                Draw(pixels,w,1316+j*27,262-j,27,31,title[j].ToString(),false,22.5f,Color.FromArgb(255,248,209,112));
        }
        if(code=="610114")
        {
            Draw(pixels,w,1359,421,172,39,"航空科技馆",false,33,Color.FromArgb(255,24,56,82));
            Draw(pixels,w,1357,419,172,39,"航空科技馆",false,33,Color.FromArgb(255,9,100,161));
        }
        if(code=="610115")
            Draw(pixels,w,1536,254,14,37,"長生殿",true,10.6f,Color.FromArgb(255,246,197,99));
        if(code=="610124")
            Draw(pixels,w,1010,465,81,184,"老子手植銀杏",true,27.5f,Color.FromArgb(255,240,204,133));
        if(code=="500104")
        {
            // The plaza names the wider industrial heritage park.
            const string name="重庆工业文化博览园";
            Draw(pixels,w,1138,551,515,48,name,false,43,Color.FromArgb(255,50,33,31));
            Draw(pixels,w,1136,549,515,48,name,false,43,Color.FromArgb(255,139,90,65));
        }
        if(code=="500106")
        {
            var gold=Color.FromArgb(255,230,186,108);
            Draw(pixels,w,1463,282,133,42,"口器磁",false,33,gold);
            Draw(pixels,w,1369,366,28,174,"入夜來萬盞明燈",true,19.2f,gold);
            Draw(pixels,w,1671,365,28,174,"白日裏千人拱手",true,19.2f,gold);
        }
        if(code=="500109")
        {
            // Nine lines of eaves on the distant summit. Fit the repeated bays
            // into the original height, preserving the finial and tree line.
            const int x=1451, y=326, width=40;
            var sample=new byte[width*4*51];
            for(int row=0;row<51;row++)
                Array.Copy(pixels,4*((y+row)*w+x),sample,4*width*row,width*4);
            ReadOnlySpan<int> storeys=[0,8,16,8,16,24,32,40];
            for(int row=0;row<51;row++)
            {
                int source=row<42?storeys[row/6]+(row%6)*8/6:40+(row-42)*10/8;
                Array.Copy(sample,4*width*source,pixels,4*((y+row)*w+x),width*4);
            }
        }
        if(code=="500117")
        {
            Draw(pixels,w,1360,202,77,25,"門國護",false,19.3f,Color.FromArgb(255,175,207,219));
            Draw(pixels,w,1343,342,101,21,"鍵關蜀全",false,17.7f,Color.FromArgb(255,144,62,51));
        }
        if(code=="500153")
        {
            Draw(pixels,w,1268,303,185,49,"安陶小镇",false,38.5f,Color.FromArgb(255,144,67,35));
            Draw(pixels,w,1266,301,185,49,"安陶小镇",false,38.5f,Color.FromArgb(255,247,191,92));
        }
        if(code=="500230")
        {
            // The tablet slopes away from the eye at the east end.
            var gold=Color.FromArgb(255,242,195,102);
            for(int i=0;i<3;i++)
                Draw(pixels,w,1254+i*55,265-i*11,52,50,"殿子天"[i].ToString(),false,42,gold);
        }
        if(code=="500233")
            Draw(pixels,w,1283,558,39,14,"上直雲梯",false,9.5f,Color.FromArgb(255,239,220,168));
        if(code=="500235")
        {
            var chalk=Color.FromArgb(255,232,229,215);
            for(int i=0;i<4;i++)
                Draw(pixels,w,1396+i*67,476-i*7,65,68,"清風上江"[i].ToString(),false,58, chalk);
        }
        if(code=="500243")
            Draw(pixels,w,1375,493,81,31,"宮黎九",false,23.8f,Color.FromArgb(255,218,165,85));
        if(code=="440310")
        {
            // Restore the red raised characters on the small weathered stone plaque.
            for(int y=341;y<360;y++)
            for(int x=1388;x<1447;x++)
            {
                int i=4*(y*w+x);
                int grain=(pixels[i+1]-70)/5;
                pixels[i]=(byte)(83+grain);
                pixels[i+1]=(byte)(95+grain);
                pixels[i+2]=(byte)(105+grain);
            }
            Draw(pixels,w,1388,341,59,19,"居世萬大",false,14,Color.FromArgb(255,197,68,35));
        }
        if(code=="440112")
            Draw(pixels,w,1212,228,479,76,Academy,false,61,Color.FromArgb(255,44,42,39));
    }

    // Registered architectural details share the plate's diffuse material.
    // Reuse the hand-painted bays as a texture, before any light or crop is
    // applied. Sample right to left so no unread texels are overwritten.
    private static void ProjectBays(byte[] pixels,int stride,int left,int top,int width,int height,int painted,int count)
    {
        for(int y=top;y<top+height;y++)
        for(int x=width-1;x>=0;x--)
        {
            float u=Math.Max(0,(x+.5f)*count/painted-.5f);
            int i=(int)u;
            float t=u-i;
            int row=(y*stride+left)*4;
            for(int c=0;c<3;c++)
                pixels[row+4*x+c]=(byte)MathF.Round(float.Lerp(pixels[row+4*i+c],pixels[row+4*(i+1)+c],t));
        }
    }

    private static void Draw(byte[] pixels,int stride,int x,int y,int width,int height,
        string text,bool vertical,float fontSize,Color color)
    {
        using var buffer=new CanvasRenderTarget(CanvasDevice.GetSharedDevice(),width,height,96);
        using var font=new CanvasTextFormat
        {
            FontFamily=char.IsAscii(text[0])?"Segoe UI Black":"KaiTi, STKaiti, Microsoft YaHei UI",
            FontSize=fontSize,HorizontalAlignment=CanvasHorizontalAlignment.Center,
            VerticalAlignment=CanvasVerticalAlignment.Center,
            WordWrapping=CanvasWordWrapping.NoWrap
        };
        using(var ds=buffer.CreateDrawingSession())
        {
            ds.Clear(Color.FromArgb(0,0,0,0));
            float dx=width/(float)(vertical?1:text.Length),dy=height/(float)(vertical?text.Length:1);
            for(int j=0;j<text.Length;j++)
                ds.DrawText(text[j].ToString(),new Rect(vertical?0:dx*j,vertical?dy*j:0,dx,dy),color,font);
        }
        var ink=buffer.GetPixelBytes();
        for(int j=0;j<height;j++)
        for(int i=0;i<width;i++)
        {
            int dst=((y+j)*stride+x+i)*4,src=(j*width+i)*4;
            int inv=255-ink[src+3];
            if(inv==255)continue;
            for(int c=0;c<3;c++)
                pixels[dst+c]=(byte)Math.Min(255,ink[src+c]+(pixels[dst+c]*inv+127)/255);
        }
    }
}
