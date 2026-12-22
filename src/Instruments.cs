using System.Numerics;
using Windows.UI;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;

using Microsoft.Graphics.Canvas.UI.Xaml;
using Oblivious.Core;
namespace Oblivious;
public sealed partial class MainWindow
{
    private void DrawMeter(DetailTile tile,int id,Weather w,double value,double[] trace,MoonPhase moon)
    {
        if(!double.IsFinite(value)){tile.Image.Source=null;return;}
        try {
            var device=AcquireWeatherDevice();
            // All twelve meters use fixed-size surfaces in a Viewbox. Reuse each
            // tile's own device-backed surface across weather and theme changes.
            var graphic=tile.Image.Source as CanvasImageSource;
            if(graphic==null || graphic.Device!=device)
                graphic=new CanvasImageSource(device,300,142,192);
            using(var ds=graphic.CreateDrawingSession(Microsoft.UI.Colors.Transparent)){
                ds.Transform=Matrix3x2.CreateTranslation(0,-34);
                PaintMeter(ds,id,w,value,trace,moon);
            }
            if(!ReferenceEquals(tile.Image.Source,graphic))tile.Image.Source=graphic;
        }
        catch(Exception ex)when(ex is System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException){
            WeatherGraphics.ReportLoss(_weatherDevice, ex);
            // Values and accessible labels remain readable through a graphics reset.
            tile.Image.Source=null;
            _detailDrawn=null;
        }
    }

    private void PaintMeter(CanvasDrawingSession ds,int id,Weather w,double value,double[] trace,MoonPhase moon)
    {
        var light=!Dark;
        var text=Contrast?NormalInk.Color:default;
        Color C(int rgb,byte alpha=255)=>Contrast?text:Tint(rgb,alpha);
        Color baseLine=light?C(0xDCE7F5):C(0x404767);
        Color mark=light?C(0x226DBB):C(0x94C8FF);
        Color rim=light?C(0xF9FCFF):C(0xFFFFFF);
        static Vector2 P(float x,float y,float r,double degrees){
            double a=degrees*Math.PI/180;
            return new(x+r*(float)Math.Cos(a),y+r*(float)Math.Sin(a));
        }
        static Color Mix(Color a,Color b,float f)=>Color.FromArgb(255,(byte)(a.R+(b.R-a.R)*f),(byte)(a.G+(b.G-a.G)*f),(byte)(a.B+(b.B-a.B)*f));
        void Seg(Vector2 a,Vector2 b,Color color,float thick){
            ds.DrawLine(a,b,color,thick);ds.FillCircle(a,thick/2,color);ds.FillCircle(b,thick/2,color);
        }
        void Arc(float x,float y,float radius,double start,double end,Color c,float stroke,Color? last=null){
            var prev=P(x,y,radius,start);
            int steps=(int)Math.Ceiling(Math.Abs(end-start)/2);
            for(int i=1;i<=steps;i++){
                float f=i/(float)steps;var next=P(x,y,radius,start+(end-start)*f);
                Seg(prev,next,last.HasValue?Mix(c,last.Value,f):c,stroke);prev=next;
            }
        }
        void Circle(Vector2 pos,float radius,Color fill){ds.FillCircle(pos,radius+2.6f,rim);ds.FillCircle(pos,radius,fill);}
        void Poly(List<Vector2> points,Color fill){
            using var shape=CanvasGeometry.CreatePolygon(ds.Device,points.ToArray());ds.FillGeometry(shape,fill);
        }
        if(Contrast){
            baseLine=_ui.UIElementColor(Windows.UI.ViewManagement.UIElementType.GrayText);
            rim=NormalBackground.Color;
        }
        if(id is 0 or 1 or 9){
            var available=trace.Where(double.IsFinite).ToArray();
            if(available.Length<2)return;
            double middle=(available.Min()+available.Max())/2;
            double range=Math.Max(id==9?5:4,available.Max()-available.Min());
            var y=trace.Select(v=>(float)(89-50*(v-middle)/range)).ToArray();
            if(available.Length<7){
                for(int k=0;k<6;k++)
                    if(float.IsFinite(y[k]) && float.IsFinite(y[k+1]))
                        Seg(new(25+k*41.6667f,y[k]),new(25+(k+1)*41.6667f,y[k+1]),k<5?mark:baseLine,6);
                Circle(new(25+5*41.6667f,y[5]),8,mark);
                return;
            }
            Color tone=id==0?(light?C(0x049BAB):C(0x1ABEC8)):id==1?C(0xE56376):mark;
            var curve=new List<Vector2>();
            for(int k=0;k<6;k++){
                float a=y[Math.Max(0,k-1)],b=y[k],c=y[k+1],d=y[Math.Min(k+2,6)];
                for(int j=0;j<24;j++){
                    float t=j/24f;
                    float v=.5f*(2*b+(-a+c)*t+(2*a-5*b+4*c-d)*t*t+(-a+3*b-3*c+d)*t*t*t);
                    curve.Add(new(25+41.6667f*(k+t),v));
                }
            }
            curve.Add(new(275,y[^1]));
            if(id==0 && !Contrast){
                var polygon=curve.ToList();polygon.Add(new(275,162));polygon.Add(new(25,162));
                Poly(polygon,light?C(0x2FC8CE,29):C(0x5399B8,32));
            }
            for(int i=1;i<curve.Count;i++)Seg(curve[i-1],curve[i],i<=120?tone:baseLine,7.6f);
            Circle(curve[120],9,tone);return;
        }
        if(id is 2 or 3){
            float fraction=(float)Math.Clamp(id==2?value/100:value/25,0,1);
            if(Contrast){
                // A solid fill would obscure the numeric overlay in a two-colour theme.
                // Vary the width of the outline to preserve the same level information.
                ds.DrawCircle(150,105,65,baseLine,1.5f);
                if(fraction>0)Arc(150,105,65,-90,-90+360*fraction,text,6);
                return;
            }
            ds.FillCircle(150,105,65,light?C(0xEDF3FC):C(0x374064));
            ds.DrawCircle(150,105,65,light?C(0xD9E3F2):C(0x505875),1);
            float top=170-130*fraction;
            var water=new List<Vector2>();
            for(float x=85;x<=215;x+=.5f) {
                float bottom=105+MathF.Sqrt(4225-(x-150)*(x-150));
                var level=top+2*MathF.Sin((x-105)/12f);
                if(bottom>level)water.Add(new(x,Math.Max(210-bottom,level)));
            }
            foreach(var p in water.AsEnumerable().Reverse().ToList())
                water.Add(new(p.X,105+MathF.Sqrt(4225-(p.X-150)*(p.X-150))));
            if(water.Count>=4)Poly(water,id==2?C(0x97AED6,110):C(0x508DF8,175));return;
        }
        if(id==4){
            ds.Transform=Matrix3x2.CreateTranslation(-10,-30);
            for(int j=0;j<4;j++)Arc(86,100,47,12+90*j,78+90*j,baseLine,4);
            if(!w.HasDirection || value<.5)return;
            double angle=w.WindDirection-90;
            Arc(86,100,47,angle-14,angle+14,mark,4);
            var dot=P(86,100,20,angle);
            var tip=P(86,100,35,angle+180);
            Poly([tip,P(dot.X,dot.Y,11,angle+90),P(dot.X,dot.Y,11,angle-90)],mark);
            ds.FillCircle(dot,10.8f,mark);return;
        }
        if(id==5){
            for(int i=0;i<7;i++){
                float x=20+i*17.5f;
                ds.FillRoundedRectangle(x,53,10,106,5,5,baseLine);
                float h=(float)Math.Clamp(value*1.06,0,106);
                if(h>0)ds.FillRoundedRectangle(x,159-h,10,h,Math.Min(h/2,5),Math.Min(h/2,5),light?C(0x467DEC):C(0x6998FF));
            }
            return;
        }
        if(id==6){
            int[] col=[0x80B72C,0xFFE121,0xFF9512,0xDE4145,0x8B4FC8];
            for(int i=0;i<5;i++)Arc(150,104,57.5f,122+i*60,174+i*60,C(col[i]),6);
            double[] levels=[0,3,6,8,11,15];
            int band=Math.Clamp(levels.Count(x=>x<=value)-1,0,4);
            double ratio=Math.Clamp((value-levels[band])/(levels[band+1]-levels[band]),0,1);
            Circle(P(150,104,57.5f,122+60*band+ratio*52),7.6f,C(col[band]));return;
        }
        if(id==7){
            Arc(150,106,60,120,420,baseLine,6);
            int[] colors=[0x83C35C,0xF3C23B,0xFF843B,0xE74B59,0xAA5FD1,0xA23850];
            double[] levels=[0,50,100,150,200,300,500];
            int band=Math.Clamp(levels.Count(x=>x<value)-1,0,5);
            double ratio=Math.Clamp((value-levels[band])/(levels[band+1]-levels[band]),0,1);
            for(int k=0;k<=band;k++)Arc(150,106,60,120+50*k,120+50*(k+(k==band?ratio:1)),C(colors[k]),6,C(colors[Math.Min(k+1,band)]));
            Circle(P(150,106,60,120+50*(band+ratio)),8.4f,C(colors[band]));return;
        }
        if(id==8){
            ReadOnlySpan<double> thresholds=[20,10,5,1,0];
            for(int k=0;k<5;k++){
                float width=92+k*25;
                var col=Mix(light?C(0x88D0B0):C(0xA6DCC3),C(0x19975B),k/4f);
                ds.FillRoundedRectangle(150-width/2,42+k*19,width,10,5,5,value>=thresholds[k]?col:baseLine);
            }
            return;
        }
        if(id==10){
            Vector2 SunPoint(float t)=>new(82+t*136,114-58*MathF.Sin(MathF.PI*t));
            ds.DrawLine(24,114,276,114,baseLine,1.4f);
            for(int i=-67;i<203;i++){
                float f=i/136f;
                Color col=i<0||i>=136?baseLine:Mix(C(0xE87133),C(0x8D2AB8),f);
                Seg(SunPoint(f),SunPoint((i+1)/136f),col,7);
            }
            Circle(SunPoint(0),4,C(0xABB3C6));Circle(SunPoint(1),4,C(0xABB3C6));
            if(w.Days[0] is not {Sunrise:{} dawn,Sunset:{} dusk} || dusk<=dawn || w.Time<dawn || w.Time>dusk)return;
            Vector2 s=SunPoint((float)((w.Time-dawn).TotalMinutes/(dusk-dawn).TotalMinutes));
            ds.FillCircle(s,13,rim);ds.FillCircle(s,5,C(0xF46130));
            for(int a=0;a<360;a+=45)Seg(P(s.X,s.Y,7,a),P(s.X,s.Y,9,a),C(0xF46130),1.3f);
            return;
        }
        if(id==11){
            ds.FillCircle(150,105,65,Contrast?rim:baseLine);
            if(Contrast)ds.DrawCircle(150,105,65,text,1.5f);
            if(moon.Lit<.001)return;
            var shape=new List<Vector2>();
            for(int k=0;k<=160;k++)shape.Add(P(150,105,65,-90+k*180.0/160));
            for(int k=160;k>=0;k--){
                var p=P(150,105,65,-90+k*180.0/160);
                shape.Add(new(150+(float)(1-2*moon.Lit)*(p.X-150),p.Y));
            }
            if(!moon.Waxing)shape=shape.Select(p=>new Vector2(300-p.X,p.Y)).ToList();
            Poly(shape,C(0xF4BD42));
            ds.DrawCircle(150,105,65,light?C(0x264466,30):C(0xFFFFFF,38),1);
        }
    }
}
