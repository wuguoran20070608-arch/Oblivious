using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Brushes;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Oblivious.Core;
using System.Numerics;
using System.Globalization;
using Windows.Foundation;
using Windows.UI;
using V=System.Numerics.Vector2;
using M=System.Numerics.Matrix3x2;
using static System.MathF;

namespace Oblivious;

internal readonly record struct Stage(float W,float H,float FootX,float FootY,float PersonHeight,
    float BankWidth,float BankHeight,float ShoreX,float ShoreY,float Horizon,float LightX,float LightY)
{
    public static Stage Layout(float w,float h,SceneWeather s,float clearWidth=0,float headerHeight=0)
    {
        if(s.Landscape is {} area)
        {
            var view=ArtFrame.Fit(w,h,area);
            var (x,y,size)=area.Plan is {} plan ? view.Stand(plan,w,h,clearWidth,headerHeight) : (w*.55f,h*.91f,0f);
            var sun=SunLight.For(s);
            return new Stage(w,h,x,y,size,0,0,0,0,view.Y(area.Horizon>0?area.Horizon:.72f),
                view.X(.54f+.32f*sun.Side),view.Y(.35f-.27f*sun.Elevation));
        }
        float ground=h*.922f;
        float compact=Math.Clamp((866-w)/375,0,1);
        compact=compact*compact*(3-2*compact);
        float height=Min(h*(.475f-.033f*compact),Min(w*.294f,246));
        // Always reserve room for a raised umbrella, even during a weather transition.
        height=Min(height,Max(36,(ground-headerHeight-7)*.787f));
        if(clearWidth>0)height=Min(height,Max(50,(w-clearWidth-24)*.91f));
        // Leave the right third to the local landmark, including when a narrow window crops it.
        float anchor=Max(w*(s.Landscape==null ? .585f+.153f*compact : .566f+.060f*compact),
            clearWidth+height*.374f+9);
        anchor=Min(anchor,w-.622f*height-5);
        float bankWidth=Max(w*.895f,anchor/.68f);
        float bankHeight=Math.Clamp(bankWidth/3,h*.415f,h*.61f);
        // Image brush and its reflection share the same centered UniformToFill projection.
        float sw=Max(w,3*h),sh=sw/3;
        float shoreY=s.Key switch { "storm"=>.696f, "night"=>.684f, "cloudnight"=>.704f, "cloud"=>.69f,
            "dusk"=>.634f,"fog"=>.66f,"snow"=>.66f, _=>.666f };
        if (s.Landscape is { Horizon: >0 } scene) shoreY=scene.Horizon;
        float sunY=s.Key switch { "night"=>.376f,"cloudnight"=>.308f,"dusk"=>.503f,"storm"=>.37f,_=>.39f };
        float sunX=s.Key switch { "night"=>.707f,"cloudnight"=>.68f,"dusk"=>.711f,"storm"=>.737f,_=>.63f };
        return new Stage(w,h,anchor,ground,height,bankWidth,bankHeight,
            anchor+.31f*bankWidth,ground-(s.Snow?.746f:.71f)*bankHeight,
            h*.5f+(shoreY-.5f)*sh, w*.5f+(sunX-.5f)*sw,h*.5f+(sunY-.5f)*sh);
    }
}

internal sealed partial class LandscapePainter
{
    private CanvasDevice device=null!;
    private CanvasDrawingSession d=null!;
    private M world;
    private Stage stage;
    private SceneWeather sky;
    private Outfit clothes;
    private WindField field=null!;
    private bool light, still;
    private float w,h,t,side,force,depth,protectedWidth,toolsHeight;
    private readonly Dictionary<string,CanvasGeometry> paths=new();
    private (bool snow, int color)? tone;
    private CanvasStrokeStyle round=null!;
    private int tint;
    private float ambience;
    internal bool HasVisibleTraveler { get; private set; }

    public void Attach(CanvasDevice value)
    {
        device=value;
        round=new CanvasStrokeStyle { StartCap=CanvasCapStyle.Round,EndCap=CanvasCapStyle.Round,LineJoin=CanvasLineJoin.Round };
        LoadExtras();
    }
    public void Release()
    {
        foreach(var path in paths.Values) path.Dispose();
        paths.Clear();tone=null;
        foreach(var brush in gradients.Values)brush.Dispose();
        gradients.Clear();
        round?.Dispose();
        ReleaseExtras();
    }
    public void Render(CanvasDrawingSession ds,float width,float height,SceneWeather input,Outfit outfit,WindField wind,
        bool person,MotionQuality mode,CanvasBitmap bank,ColorMatrixEffect map,SceneBlend? mix=null,
        CanvasBitmap? green=null,CanvasBitmap? white=null,float clearWidth=0,float headerHeight=0)
    {
        d=ds; world=ds.Transform;
#if VERIFY
        DrawnStars=WaterMarks=Outside=People=0;
        if(PixelAudit.Enabled){footMarks.Clear();particleMarks.Clear();}
#endif
        w=width;h=height;
        sky=input; clothes=outfit; field=wind;
        t=(float)wind.Time;
        light=mode==MotionQuality.Light || input.Illumination==LightQuality.Economy;
        still=mode==MotionQuality.Still;
        side=wind.Side*wind.Gust(.22f);
        depth=wind.Depth*wind.Gust(.18f);
        force=wind.Power*wind.Gust();
        protectedWidth=clearWidth;toolsHeight=headerHeight;
        SwitchPass(input);
        HasVisibleTraveler=person && stage.PersonHeight>0;
        bool fading=mix is {InFlight:true} && green!=null && white!=null;
        if(fading)
        {
            // The same weights drive all atmospheric effects; one traveler is composited between passes.
            for(int i=0;i<mix!.Count;i++)
            {
                float weight=mix.Weight(i);
                if(weight<.0001f)continue;
                var incoming=mix.At(i);
                SwitchPass(incoming);
                using(var layer=d.CreateLayer(weight))
                {
                    SkyPass();WaterPass();WildlifePass();Precipitation(false);
                }
            }
            for(int i=0;i<mix.Count;i++)
            {
                if(mix.Weight(i)<.0001f)continue;
                SwitchPass(mix.At(i));
                Bank(sky.Snow?white!:green!,map,mix.Opacity(i));
            }
            for(int i=0;i<mix.Count;i++)
            {
                if(mix.Weight(i)<.0001f)continue;
                SwitchPass(mix.At(i));
                using(var layer=d.CreateLayer(mix.Weight(i)))Plants(false);
            }
            if(person)TravelerDuringBlend(mix,input);
            else ResetPose();
            for(int i=0;i<mix.Count;i++)
            {
                if(mix.Weight(i)<.0001f)continue;
                SwitchPass(mix.At(i));
                using(var layer=d.CreateLayer(mix.Weight(i))) { Plants(true);Precipitation(true); }
            }
        }
        else
        {
            SkyPass();WaterPass();WildlifePass();Precipitation(false);
            Bank(bank,map);
            Plants(false);
            if(HasVisibleTraveler)DrawTraveler();
            else ResetPose();
            Plants(true);Precipitation(true);
        }
        d.Transform=world;
        d=null!;
    }

    private void SwitchPass(SceneWeather scene)
    {
        sky=scene;
        view=ArtFrame.Fit(w,h,sky.Landscape);
        sun=SunLight.For(scene);
        stage=Stage.Layout(w,h,sky,protectedWidth,toolsHeight);
        (tint,ambience)=sky.Night ? (0x102445,.46f) : sky.Key switch
        {
            "storm"=>(0x192745,.42f), "rain"=>(0x183B4F,.30f),"overcast"=>(0x33506A,.20f),
            "fog"=>(0x58788A,.24f),"dusk"=>(0x893F59,.20f),"snow"=>(0x6698DA,.12f),_=>(0,.0f)
        };
    }
    private float VisibilityAt(float x,float y)
    {
        float left=Smooth((x-protectedWidth-6)/Max(38,w*.065f));
        float top=y<toolsHeight+17 ? Smooth((y-toolsHeight+8)/25):1;
        return left*top;
    }

    private void Bank(CanvasBitmap land,ColorMatrixEffect color,float opacity=1)
    {
        if (sky.Landscape!=null) return;
        int key=sky.Night ? 1:sky.Key switch { "storm"=>2,"rain"=>3,"overcast"=>4,"fog"=>5,
            "dusk"=>6,"snow"=>7,_=>sky.Temperature<9?8:0 };
        if(tone!=(sky.Snow,key))
        {
            tone=(sky.Snow,key);
            color.Source=land;
            var (r,g,b,blue)=key switch
            {
                1=>(.135f,.24f,.46f,.065f),2=>(.29f,.32f,.52f,.068f),3=>(.40f,.51f,.59f,.046f),
                4=>(.62f,.72f,.76f,.025f),5=>(.55f,.68f,.78f,.08f),6=>(.84f,.52f,.54f,.045f),
                7=>(.91f,.94f,1f,0f),8=>(.78f,.71f,.68f,.025f),_=>(.91f,.91f,.91f,0f)
            };
            color.ColorMatrix=new Matrix5x4{M11=r,M22=g,M33=b,M44=1,M41=.005f,M42=blue*.48f,M43=blue};
        }
        d.Transform=M.CreateScale(-1,1)*M.CreateTranslation(stage.ShoreX,stage.ShoreY)*world;
        d.DrawImage(color,new Rect(0,0,stage.BankWidth,stage.BankHeight),land.Bounds,opacity);
        d.Transform=world;
    }

    private static float Clamp(float v,float lo,float hi)=>Math.Clamp(v,lo,hi);
    private static byte Byte(float value) => (byte)Clamp(value,0,255);
    private static Color C(int rgb,float a=1) => Color.FromArgb(Byte(255*a),(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
    private static int Blend(int a,int b,float factor)
    {
        factor=Clamp(factor,0,1);
        int Channel(int shift) => (int)(((a>>shift)&255)*(1-factor)+((b>>shift)&255)*factor+.5f);
        return (Channel(16)<<16)|(Channel(8)<<8)|Channel(0);
    }
    private Color Paint(int rgb,float alpha=1) => C(Blend(rgb,tint,ambience),alpha);
    private void Line(float ax,float ay,float bx,float by,Color c,float size=1) =>
        d.DrawLine(ax,ay,bx,by,c,size,round);
    private void Dot(float x,float y,float radius,Color c) => d.FillCircle(x,y,radius,c);
    private void Oval(float x,float y,float rx,float ry,Color c) => d.FillEllipse(x,y,rx,ry,c);
    private void Oval(float x,float y,float rx,float ry,Color c,float theta)
    {
        var old=d.Transform;
        d.Transform=M.CreateRotation(theta,new V(x,y))*old;
        d.FillEllipse(x,y,rx,ry,c);
        d.Transform=old;
    }
    private static float Frac(float x) => x-Floor(x);
    private static float Random1(int i)
    {
        uint n=unchecked((uint)(i*1933373+73517));
        n=(n^(n>>15))*0x7feb352du;
        n=(n^(n>>13))*0x846ca68bu;
        return (n^(n>>16))/4294967296f;
    }
    private static float Smooth(float x) { x=Clamp(x,0,1);return x*x*(3-2*x); }
    private static float Window(float x,float start,float end,float feather)=>
        Smooth((x-start)/feather)*Smooth((end-x)/feather);
    private static V Rot(float angle,float radius) => new(Cos(angle)*radius,Sin(angle)*radius);

    // Paths are immutable pieces of the jointed character and are built just once per device.
    private CanvasGeometry PathFor(string shape)
    {
        if(paths.TryGetValue(shape,out var path)) return path;
        using var builder=new CanvasPathBuilder(device);
        var parts=shape.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        int n=0;
        V Point() => new(float.Parse(parts[n++],CultureInfo.InvariantCulture),float.Parse(parts[n++],CultureInfo.InvariantCulture));
        bool open=false;
        while(n<parts.Length)
        {
            switch(parts[n++])
            {
                case "M": if(open) builder.EndFigure(CanvasFigureLoop.Open); builder.BeginFigure(Point());open=true;break;
                case "L": builder.AddLine(Point());break;
                case "Q": builder.AddQuadraticBezier(Point(),Point());break;
                case "C": builder.AddCubicBezier(Point(),Point(),Point());break;
                case "Z":builder.EndFigure(CanvasFigureLoop.Closed);open=false;break;
                default: throw new FormatException("Invalid shape " + shape);
            }
        }
        if(open) builder.EndFigure(CanvasFigureLoop.Open);
        path=CanvasGeometry.CreatePath(builder);
        paths.Add(shape,path);
        return path;
    }
    private void Fill(string path,int rgb,float a=1) => d.FillGeometry(PathFor(path),Paint(rgb,a));
    private void Stroke(string path,int rgb,float width,float a=1) => d.DrawGeometry(PathFor(path),Paint(rgb,a),width,round);
    partial void LoadExtras();
    partial void ReleaseExtras();
    partial void SkyPass();
    partial void WaterPass();
    partial void WildlifePass();
    partial void Plants(bool near);
    partial void Traveler();
    partial void Precipitation(bool front);
}
