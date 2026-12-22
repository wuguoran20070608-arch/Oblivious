using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.Graphics.Canvas.UI.Xaml;
using System.Numerics;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.UI;
using Microsoft.UI;
using Oblivious.Core;
namespace Oblivious;

internal sealed partial class Atlas : IDisposable
{
    public readonly RegionalForecast Data;
    readonly CanvasDevice device=WeatherGraphics.Current;
    internal CanvasDevice Device => device;
    readonly Dictionary<string,CanvasGeometry> geo=[];
    readonly List<(Rect bounds,MapSample sample)> hits=[];
    CanvasImageSource? source;
    CanvasBitmap? field;
    (int,int) fieldKey=(-1,-1);
    float width,height,dpi,scale;
    Vector2 center;
    Vector2 World(double lon,double lat)=>new((float)(MapRegion.Wrap(lon-Data.Region.X)*1000),(float)((Data.Region.Y-MapRegion.Mercator(lat))*1000));
    internal bool Fahrenheit {get;set;}
    internal void Restore(Vector2 position,float zoom){center=position;scale=zoom;if(width>0)Clamp();}
    internal void Invalidate(){fieldKey=(-1,-1);}
    static Color Ink(int v,byte a=255)=>Color.FromArgb(a,(byte)(v>>16),(byte)(v>>8),(byte)v);
    static CanvasTextFormat Font(float size)=>new(){FontFamily="Microsoft YaHei UI",FontSize=size,FontWeight=Microsoft.UI.Text.FontWeights.SemiBold,HorizontalAlignment=CanvasHorizontalAlignment.Center,VerticalAlignment=CanvasVerticalAlignment.Center,WordWrapping=CanvasWordWrapping.NoWrap};
    readonly CanvasTextFormat names=Font(14), values=Font(13), note=Font(12);
    public Atlas(RegionalForecast data){
        Data=data;
        foreach(var g in data.Lines) Add(g.Key,g.Value,g.Key is "green" or "urban" or "water" or "lake" or "city");
        if(data.Region.Districts.Count!=0)Add("area",data.Region.Districts,true);
    }
    void Add(string category,IEnumerable<int[][]> shapes,bool closed){
        using var builder=new CanvasPathBuilder(device);
        foreach(var shape in shapes) foreach(var ring in shape){
            if(ring.Length<4 || ring.Length%2!=0)continue;
            for(int i=0;i<ring.Length;i+=2){
                var xy=World(ring[i]*.00001,ring[i+1]*.00001);
                if(i==0)builder.BeginFigure(xy); else builder.AddLine(xy);
            }
            builder.EndFigure(closed?CanvasFigureLoop.Closed:CanvasFigureLoop.Open);
        }
        geo[category]=CanvasGeometry.CreatePath(builder);
    }
    float Min=>Math.Max(width/2039,height/1679);
    public float Scale=>scale;
    public Vector2 Center=>center;
    public void Reset(){
        scale=Math.Max(Min,Math.Min(width/825,height/686));center=Vector2.Zero;Clamp();
    }
    public void Focus(MapSample p){
        center=World(p.lon,p.lat);Clamp();
    }
    void Clamp(){
        scale=Math.Max(Min,Math.Min(6f,scale));
        float x=Math.Max(0,1020-width/(2*scale)),y=Math.Max(0,840-height/(2*scale));
        center=Vector2.Clamp(center,new(-x,-y),new(x,y));
    }
    Vector2 Half=>new(width/2,height/2);
    Vector2 ToWorld(Vector2 p)=>(p-Half)/scale+center;
    Vector2 ToScreen(double x,double y)=>(World(x,y)-center)*scale+Half;
    public void Zoom(float factor,Vector2? pixel=null){
        var p=pixel??Half;
        var before=ToWorld(p);
        scale*=factor;Clamp();center+=before-ToWorld(p);Clamp();
    }
    public void Pan(Vector2 delta){
        center-=delta/scale;Clamp();
    }
    public MapSample Pick(Vector2 pixel){
        foreach(var item in hits)if(item.bounds.Contains(new Point(pixel.X,pixel.Y))) return item.sample;
        var w=ToWorld(pixel);
        return Data.Pin(Data.Region.X+w.X/1000d,MapRegion.Latitude(Data.Region.Y-w.Y/1000d));
    }
    // Reuse one 193 x 145 bilinear interpolation for all camera changes in the same hour.
    CanvasBitmap Weather(int layer,int frame){
        if(field!=null && fieldKey==(layer,frame))return field;
        const int nx=193,ny=145;
        byte[] pixels=new byte[nx*ny*4];
        for(int y=0;y<ny;y++) for(int x=0;x<nx;x++){
            var v=Data.Value(Data.Region.West+2.04*x/(nx-1),MapRegion.Latitude(Data.Region.North-1.68*y/(ny-1)),layer,frame);
            if(!double.IsFinite(v))continue;
            var c=Layer.List[layer].At(v);
            int k=(y*nx+x)*4;
            pixels[k]=c.B;pixels[k+1]=c.G;pixels[k+2]=c.R;pixels[k+3]=255;
        }
        field?.Dispose();
        field=CanvasBitmap.CreateFromBytes(device,pixels,nx,ny,DirectXPixelFormat.B8G8R8A8UIntNormalized);
        fieldKey=(layer,frame);return field;
    }
    public CanvasImageSource Draw(float w,float h,float resolution,int l,int f,MapSample selected,bool wind,bool boundaries,float bottom){
        if(source==null||width!=w||height!=h||resolution!=dpi){
            source=new CanvasImageSource(device,w,h,resolution);
            width=w;height=h;dpi=resolution;
            if(scale==0)Reset();else Clamp();
        }
        var weather=Overlay==null?Weather(l,f):null;
        using var ds=source.CreateDrawingSession(Ink(0x335477));
        bool rain=l==1 && Overlay==null;
        if(Overlay?.Mode==AtlasMode.Storms){hits.Clear();DrawStormMap(ds,Overlay,bottom);return source;}
        if(Overlay!=null)ds.Clear(Ink(0x35485C));
        var corner=ToScreen(Data.Region.West,MapRegion.Latitude(Data.Region.North));
        if(weather!=null)ds.DrawImage(weather,new Rect(corner.X,corner.Y,2040*scale,1680*scale),new Rect(.5,.5,192,144),1,CanvasImageInterpolation.Linear);
        ds.Transform=Matrix3x2.CreateScale(scale)*Matrix3x2.CreateTranslation(Half-center*scale);
        void Line(string s,int col,byte alpha,float size){if(geo.TryGetValue(s,out var g))ds.DrawGeometry(g,Ink(col,alpha),size/scale);}
        void Fill(string s,int col,byte alpha){if(geo.TryGetValue(s,out var g))ds.FillGeometry(g,Ink(col,alpha));}
        Fill("city",rain?0xD7DBD6:0xE0EAFF,36);
        Fill("lake",rain?0x85C8EB:0x082D52,90);
        Line("coast",rain?0x4B86BA:0x142E53,176,1.6f);
        Line("stream",rain?0x579CD4:0x114469,148,1.6f);
        Line("road",rain?0x756C66:0x14292E,103,.85f);
        Line("express",rain?0x805220:0x162932,146,2.4f);
        Line("express",rain?0xFFB765:0xE3EDC8,144,1.1f);
        Fill("urban",rain?0xD7DBD6:0xE0EAFF,34);
        Fill("green",rain?0x6B9C56:0x153F27,52);
        Fill("water",rain?0x85C8EB:0x082D52,rain?(byte)181:(byte)89);
        Line("water",rain?0x619CBE:0x123C57,80,.78f);
        Line("river",rain?0x77B0DE:0x0C3548,105,1.1f);
        if(boundaries)Line("area",rain?0x755969:0x1A293C,141,1.15f);
        if(scale>1.25)Line("rail",0x443647,79,.88f);
        if(scale>.82)Line("tertiary",rain?0xAD9E8A:0x143431,65,.62f);
        Line("secondary",rain?0xAC947D:0x20363C,84,.76f);
        Line("link",0x243435,79,.85f);
        float thick=Math.Clamp(.4f*scale,.1f,1.1f);
        foreach(string kind in new[]{"primary","trunk","motorway"}){
            Line(kind,rain?0xAD8A63:0x0C333D,96,1.12f+thick);
            Line(kind,rain?0xFFB765:0xD2DFC1,kind=="motorway"?(byte)132:(byte)86,.48f+thick*.64f);
        }
        ds.Transform=Matrix3x2.Identity;
        if(Overlay is {} info){DrawObservations(ds,info,selected,bottom);return source;}
        if(wind) Arrows(ds,l,f);
        hits.Clear();
        var unit=Layer.List[l];
        var marker=ToScreen(selected.lon,selected.lat);
        float edge=height-bottom;
        bool Over(Rect a,Rect b)=>a.Left<b.Right && a.Right>b.Left && a.Top<b.Bottom && a.Bottom>b.Top;
        bool visible=marker.X>=6&&marker.Y>=64&&marker.X<width-8&&marker.Y<edge-1;
        bool below=marker.Y<138;
        float bubbleW=width<500?172:196;
        float start=Math.Clamp(marker.X-bubbleW*.32f,8,Math.Max(8,width-bubbleW-8));
        var bubble=new Rect(start,marker.Y+(below?28:-72),bubbleW,36);
        if(bubble.Right>width-65 && bubble.Top<270) bubble.X=Math.Max(5,width-70-bubbleW);
        start=(float)bubble.X;
        var reserved=new Rect(bubble.X-3,Math.Min(marker.Y-10,bubble.Y-3),bubbleW+6,84);
        void Caption(string s,Vector2 loc,CanvasTextFormat style){
            var dark=Ink(0x0E1F27,170);
            ds.DrawText(s,loc+new Vector2(0,1.6f),dark,style);
            ds.DrawText(s,loc+new Vector2(-1,0),dark,style);
            ds.DrawText(s,loc+new Vector2(1,0),dark,style);
            ds.DrawText(s,loc+new Vector2(0,-1),dark,style);
            ds.DrawText(s,loc,Colors.White,style);
        }
        string Short(string name,int n)=>name.Length>n?name[..(n-1)]+"…":name;
        foreach(var city in Data.Cities){
            if(city==selected) continue;
            var p=ToScreen(city.lon,city.lat);
            float labelW=Math.Max(l is 2 or 6 or 9 ? 96:74,14*Math.Min(8,city.name.Length));
            var box=new Rect(p.X-labelW/2,p.Y-23,labelW,46);
            if(box.Left<9||box.Top<61||box.Right>width-6||box.Bottom>edge||(box.Right>width-65&&box.Top<272)||
               (visible && Over(box,reserved))||hits.Any(x=>Over(box,x.bounds)))continue;
            Caption(Short(city.name,8),p-new Vector2(0,9),names);
            Caption(unit.Text(city.data[l][f],Fahrenheit),p+new Vector2(0,10),values);
            hits.Add((box,city));
        }
        if(visible){
            var yellow=Ink(0xFFDC56);
            var pt=new Vector2(Math.Clamp(marker.X,(float)bubble.Left+12,(float)bubble.Right-12),(float)(below?bubble.Top:bubble.Bottom));
            ds.DrawLine(marker,pt,Ink(0x18212A,224),2.5f);
            ds.DrawLine(marker,pt,yellow,1);
            ds.FillCircle(marker,12,Ink(0xFFC538,90));
            ds.FillCircle(marker,7,Colors.White);
            ds.FillCircle(marker,4.4f,Ink(0xFFBC24));
            ds.FillRoundedRectangle(bubble,7,7,Ink(0x18202B,239));
            ds.DrawText(Short(selected.name,6),new Vector2(start+bubbleW*.24f,(float)bubble.Y+18),Colors.White,values);
            ds.DrawText(unit.Text(selected.data[l][f],Fahrenheit),new Vector2(start+bubbleW*.7f,(float)bubble.Y+18),yellow,values);
            hits.Add((bubble,selected));
        }
        return source;
    }
    internal void FlowField(List<WindGlyph> glyphs,int frame){
        glyphs.Clear();
        float mul=Math.Max(1,MathF.Sqrt(width*height/999000));
        for(int j=0;j<height/(34*mul);j++) for(int i=0;i<width/(40*mul);i++){
            int seed=(i*211+j*137+i*j*13)%503;
            var p=new Vector2(18+40*mul*i+seed%23-11,17+34*mul*j+seed%19-9);
            var spot=ToWorld(p);
            double x=Data.Region.X+spot.X/1000d,y=MapRegion.Latitude(Data.Region.Y-spot.Y/1000d);
            var speed=Data.Value(x,y,2,frame);
            if(!double.IsFinite(speed)||speed<.7)continue;
            double angle=Data.Value(x,y,RegionalForecast.Bearing,frame)*Math.PI/180;
            if(!double.IsFinite(angle))continue;
            bool covers=false;
            foreach(var h in hits)if(new Rect(h.bounds.X-10,h.bounds.Y-9,h.bounds.Width+20,h.bounds.Height+18)
                .Contains(new Point(p.X,p.Y))){covers=true;break;}
            if(covers)continue;
            glyphs.Add(new(p,new(-(float)Math.Sin(angle),(float)Math.Cos(angle)),.23+speed*.022,seed*.067));
        }
    }
    void Arrows(CanvasDrawingSession ds,int layer,int f){
        var color=layer==1 ? Ink(0x18293C,149):Ink(0xFFFFFF,168);
        for(int j=0;j<height/57;j++)for(int i=0;i<width/66;i++){
            var p=new Vector2(16+66*i+33*(j%2),32+57*j);
            var spot=ToWorld(p);
            double x=Data.Region.X+spot.X/1000d,y=MapRegion.Latitude(Data.Region.Y-spot.Y/1000d);
            var speed=Data.Value(x,y,2,f);
            if(!double.IsFinite(speed)||speed<.7)continue;
            double angle=Data.Value(x,y,RegionalForecast.Bearing,f)*Math.PI/180;
            if(!double.IsFinite(angle))continue;
            var dir=new Vector2(-(float)Math.Sin(angle),(float)Math.Cos(angle));
            var normal=new Vector2(-dir.Y,dir.X);
            var end=p+dir*6;
            ds.DrawLine(p-dir*(float)Math.Clamp(speed*.48,3,12),end,color,1.4f);
            ds.DrawLine(end,end-dir*5+normal*3,color,1.4f);
            ds.DrawLine(end,end-dir*5-normal*3,color,1.4f);
        }
    }
    partial void ResetOverlays();
    public void Dispose(){
        ResetOverlays();
        foreach(var g in geo.Values)g.Dispose();
        source=null;
        field?.Dispose();names.Dispose();values.Dispose();note.Dispose();
    }
}
