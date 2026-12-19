#if VERIFY
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Text;
using Oblivious.Core;
using System.Numerics;
using Windows.Foundation;
using Windows.UI;
using M=System.Numerics.Matrix3x2;
namespace Oblivious;
internal static class PortraitCheck
{
    public static async Task Run()
    {
        string FileAt(string name)=>Path.Combine(Probe.Dir,name);
        var d=CanvasDevice.GetSharedDevice();
        using var land=await CanvasBitmap.LoadAsync(d,Path.Combine(AppContext.BaseDirectory,"Assets","Life","bank.png"),96);
        using var winter=await CanvasBitmap.LoadAsync(d,Path.Combine(AppContext.BaseDirectory,"Assets","Life","winter.png"),96);
        using var map=new ColorMatrixEffect{ClampOutput=true,CacheOutput=true};
        using var image=new CanvasRenderTarget(d,380,440,96);
        using var sheet=new CanvasRenderTarget(d,1520,1320,96);
        var p=new LandscapePainter();
        p.Attach(d);
        using var label=new CanvasTextFormat{FontSize=15,FontFamily="Segoe UI Semibold"};
        foreach(string key in new[]{"day","rain","snow","suit","fog","night"})
        {
            string id=key=="suit"?"day":key;
            using var sky=await CanvasBitmap.LoadAsync(d,Path.Combine(AppContext.BaseDirectory,"Assets","Scenes",id+".png"),96);
            int[] marks=key switch
            {
                "day"=>[0,31,41,46,50,58,94,108,123,132,137,146],
                "rain"=>[0,45,53,57,62,66,71,93,118,123,132,151],
                "snow"=>[0,43,90,113,133,149,161,177,198,219,233,287],
                "suit"=>[0,24,47,64,83,132,137,140,142,145,147,157],
                _=>[0,34,67,96,131,180,210,240,300,356,403,491]
            };
            var wind=new WindField();
            p.ResetPose();
            int ix=0;
            using(var all=sheet.CreateDrawingSession())
            {
                for(int i=0;i<=marks[^1];i++)
                {
                    var s=key switch
                    {
                        "day"=>SceneWeather.Demo(id,30,i<20?0:i<90?34:45,90),
                        "rain"=>SceneWeather.Demo(id,14,i<30?20:i<87?36:14,90),
                        "snow"=>SceneWeather.Demo(id,-5,i<80?14:34,i<200?90:270),
                        "suit"=>SceneWeather.Demo(id,i<30?-8:i<65?6:i<109?14:i<156?22:30,14,270),
                        _=>SceneWeather.Demo(id)
                    };
                    wind.Update(s);
                    if(i>0)wind.Advance(1d/30);
                    if(i!=marks[ix] && i%2==0)continue;
                    using(var ds=image.CreateDrawingSession())
                    {
                        ds.Clear(Color.FromArgb(255,12,35,52));
                        ds.Transform=M.CreateTranslation(-662.22f,-310)*M.CreateScale(1.39f)*M.CreateTranslation(190,220);
                        ds.DrawImage(sky,new Rect(-154,0,1440,480),sky.Bounds);
                        p.Render(ds,1132,480,s,Outfit.Choose(s),wind,true,MotionQuality.Standard,s.Snow?winter:land,map);
                        ds.Transform=M.Identity;
                        ds.FillRectangle(0,0,380,26,Color.FromArgb(200,10,28,41));
                        ds.DrawText($"{i}   {p.Motion.Gesture}   {p.Motion.HatSeat:F2}   {p.Motion.Canopy:F2}",8,2,Color.FromArgb(255,255,255,255),label);
                    }
                    if(i!=marks[ix])continue;
                    all.DrawImage(image,(ix%4)*380,(ix/4)*440);all.Flush();
                    ix++;
                }
            }
            await sheet.SaveAsync(FileAt(key+".png"),CanvasBitmapFileFormat.Png);
        }
        p.Release();Probe.Write("PASS portrait");
    }
}
#endif
