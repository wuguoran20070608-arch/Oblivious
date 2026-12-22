using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.UI;
using Oblivious.Core;
using System.Numerics;
using System.Text.Json;
using Windows.Foundation;
using Windows.Graphics.DirectX;
using Windows.UI;

namespace Oblivious;

internal enum AtlasMode { Forecast,Radar,Nowcast,Warnings,Storms,Lightning }
internal sealed class OverlayData(AtlasMode mode)
{
    public readonly AtlasMode Mode=mode;
    public byte[]? RadarPixels,Coverage;
    public StormEvent? Storm;
    public TrackSegment[] Segments=[];
    public Flash[] Flashes=[];
    public string Badge="";
    public bool IsForecast;
    public bool IsAlert;
    public int StrokeCount;
    public static readonly Lazy<int[][]> World=new(()=>JsonSerializer.Deserialize<int[][]>(
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Assets","Atlas","world.json")))??[]);
}
internal sealed partial class Atlas
{
    internal OverlayData? Overlay;
    private CanvasBitmap? radarTile,maskTile;
    private byte[]? lastTile,lastMask;
    partial void ResetOverlays(){
        radarTile?.Dispose();maskTile?.Dispose();
        radarTile=maskTile=null;lastMask=lastTile=null;
        Overlay=null;
    }
    internal void RemoveExtra()=>ResetOverlays();
    private CanvasBitmap? Bitmap(ref CanvasBitmap? image,ref byte[]? current,byte[]? next){
        if(current==next)return image;
        image?.Dispose();current=next;
        image=next==null?null:CanvasBitmap.CreateFromBytes(device,next,512,512,DirectXPixelFormat.B8G8R8A8UIntNormalized);
        return image;
    }
    private void DrawObservations(CanvasDrawingSession ds,OverlayData view,MapSample selected,float bottom)
    {
        hits.Clear();
        // RainViewer zoom 7 centered images occupy 360 / 128 degrees in Web Mercator.
        if(view.Mode==AtlasMode.Radar && !view.IsForecast){
            float span=2812.5f*scale;
            var centerPoint=ToScreen(Data.Region.X,Data.Region.City.Latitude);
            Rect bounds=new(centerPoint.X-span/2,centerPoint.Y-span/2,span,span);
            if(Bitmap(ref radarTile,ref lastTile,view.RadarPixels) is {} tile)
                ds.DrawImage(tile,bounds,new Rect(0,0,512,512),.96f,CanvasImageInterpolation.Linear);
            if(Bitmap(ref maskTile,ref lastMask,view.Coverage) is {} mask)
                ds.DrawImage(mask,bounds,new Rect(0,0,512,512),.67f,CanvasImageInterpolation.Linear);
        }
        var marker=ToScreen(selected.lon,selected.lat);
        float edge=height-bottom;
        void Caption(string s,Vector2 p){
            ds.DrawText(s,p+new Vector2(0,1.5f),Ink(0x0E1720,222),names);
            ds.DrawText(s,p+new Vector2(1,0),Ink(0x0E1720,180),names);
            ds.DrawText(s,p-InkOffset,Ink(0x0E1720,180),names);
            ds.DrawText(s,p,Colors.White,names);
        }
        foreach(var town in Data.Cities){
            if(town==selected)continue;
            var p=ToScreen(town.lon,town.lat);
            var w=Math.Max(74,Math.Min(8,town.name.Length)*15);
            Rect box=new(p.X-w/2,p.Y-13,w,26);
            if(box.Left<8||box.Right>width-66 ||box.Top<68||box.Bottom>edge||
               Math.Abs(p.X-marker.X)<120&&Math.Abs(p.Y-marker.Y)<61 ||
               hits.Any(h=>h.bounds.Left<box.Right && h.bounds.Right>box.Left && h.bounds.Top<box.Bottom && h.bounds.Bottom>box.Top))continue;
            Caption(town.name.Length>8?town.name[..7]+"…":town.name,p);
            hits.Add((box,town));
        }
        if(view.Mode==AtlasMode.Lightning){
            foreach(var flash in view.Flashes){
                var p=ToScreen(flash.Lon,flash.Lat);
                if(p.X<0||p.X>width||p.Y<0||p.Y>edge)continue;
                var tint=Ink(0xFFDC54);
                ds.FillCircle(p,8,Ink(0xB17312,186));
                ds.DrawLine(p+new Vector2(2,-6),p+new Vector2(-3,0),tint,2.5f);
                ds.DrawLine(p+new Vector2(-3,0),p+new Vector2(3,0),tint,2.5f);
                ds.DrawLine(p+new Vector2(3,0),p+new Vector2(-2,6),tint,2.5f);
            }
        }
        if(marker.X<7 || marker.X>width-7 || marker.Y<58 || marker.Y>edge-7)return;
        var accent=view.IsAlert?0xFF784B:view.IsForecast?0x8BE7FF:0xFFDA56;
        ds.FillCircle(marker,15,Ink(accent,86));ds.FillCircle(marker,8,Colors.White);ds.FillCircle(marker,5,Ink(accent));
        string label=selected.name.Length>10?selected.name[..9]+"…":selected.name;
        if(view.Badge.Length!=0)label+="  ·  "+view.Badge;
        float bw=Math.Clamp(28+label.Length*12,96,Math.Min(264,Math.Max(96,width-16)));
        var xy=new Vector2(Math.Clamp(marker.X,bw/2+7,Math.Max(bw/2+7,width-bw/2-7)),marker.Y+(marker.Y<104?32:-36));
        ds.FillRoundedRectangle(xy.X-bw/2,xy.Y-16,bw,32,8,8,Ink(0x171F2C,238));
        ds.DrawText(label,xy,Ink(accent),values);
    }
    private static readonly Vector2 InkOffset=new(1,0);
    // Regional storm chart fits the track using the event's own longitude as its central meridian.
    private void DrawStormMap(CanvasDrawingSession ds,OverlayData view,float bottom)
    {
        ds.Clear(Ink(0x162C43));
        var storm=view.Storm;
        double originX=storm?.Lon??100,originY=storm?.Lat??0;
        double minX=0,maxX=0,minY=0,maxY=0;
        foreach(var part in view.Segments){
            foreach(var (lon,lat) in new[]{(part.X1,part.Y1),(part.X2,part.Y2)}){
                double x=MapRegion.Wrap(lon-originX),y=lat-originY;
                minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
            }
        }
        double cx=originX+(minX+maxX)/2,cy=originY+(minY+maxY)/2;
        double usable=Math.Max(86,height-bottom-67);
        double midY=65+usable/2;
        double sx=storm==null?Math.Min(width/360d,usable/172):Math.Min((width-90)/Math.Max(25,maxX-minX+9),usable/Math.Max(18,maxY-minY+7));
        sx=Math.Max(.05,sx);
        Vector2 P(double lon,double lat)=>new((float)(width*.5+MapRegion.Wrap(lon-cx)*sx),(float)(midY+(cy-lat)*sx));
        int step=storm==null?30:5;
        for(int y=-90;y<=90;y+=step){
            var p=P(cx,y);if(p.Y<4||p.Y>height)continue;
            ds.DrawLine(0,p.Y,width,p.Y,Ink(0xA4C6E5,23),1);
            if(p.Y>75&&p.Y<height-bottom)ds.DrawText(Math.Abs(y)+"°"+(y>=0?"N":"S"),new Vector2(22,p.Y-8),Ink(0x93AFCA),note);
        }
        for(int x=-180;x<180;x+=step){
            var p=P(x,cy);if(p.X<0||p.X>width)continue;
            ds.DrawLine(p.X,0,p.X,height,Ink(0xA4C6E5,23),1);
            if(p.X>35&&p.X<width-35 && sx*step>52)ds.DrawText(Math.Abs(x)+"°"+(x>=0?"E":"W"),new Vector2(p.X,(float)midY+(float)usable/2-9),Ink(0x93AFCA),note);
        }
        foreach(var line in OverlayData.World.Value){
            if(line.Length<4)continue;
            var prev=P(line[0]/100d,line[1]/100d);
            for(int i=2;i<line.Length;i+=2){
                var p=P(line[i]/100d,line[i+1]/100d);
                if(Math.Abs(p.X-prev.X)<180*sx && Math.Max(p.X,prev.X)>0 && Math.Min(p.X,prev.X)<width &&
                    Math.Max(p.Y,prev.Y)>0 && Math.Min(p.Y,prev.Y)<height)ds.DrawLine(prev,p,Ink(0x6D9AAB),1.35f);
                prev=p;
            }
        }
        if(storm==null)return;
        var amber=Ink(storm.Active?0xFF9266:0xFFDA56);
        foreach(var part in view.Segments){
            var a=P(part.X1,part.Y1);var b=P(part.X2,part.Y2);
            if(Math.Abs(a.X-b.X)>sx*90)continue;
            ds.DrawLine(a,b,Ink(0x0D1826,199),5);
            ds.DrawLine(a,b,amber,2.2f);
            ds.FillCircle(a,2.7f,Ink(0xFFF0BB));
        }
        var m=P(storm.Lon,storm.Lat);
        ds.FillCircle(m,16,Ink(0xFFCC64,66));ds.FillCircle(m,8,Colors.White);ds.FillCircle(m,5,amber);
        float tx=Math.Clamp(m.X,80,Math.Max(80,width-80)),ty=m.Y>112?m.Y-29:m.Y+30;
        ds.FillRoundedRectangle(tx-69,ty-14,138,28,6,6,Ink(0x111D29,239));
        ds.DrawText(storm.Name,new Vector2(tx,ty),amber,names);
        view.StrokeCount=view.Segments.Length;
    }
}
