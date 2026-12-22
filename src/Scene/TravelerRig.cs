using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.Brushes;
using System.Numerics;
using Oblivious.Core;
using V=System.Numerics.Vector2;
using M=System.Numerics.Matrix3x2;
using static System.MathF;

namespace Oblivious;

internal sealed partial class LandscapePainter
{
    private readonly Dictionary<(int,int),CanvasLinearGradientBrush> gradients=new();
    private readonly record struct Fabric(int Deep, int Base, int Lit, int Edge);
    private Fabric fabric, pants;
    private M root,body,face;
    private float breath,flutter;
    public TravelerMotion Motion {get;}=new();
    private double lastPoseTime=-1;
    public void ResetPose()=>lastPoseTime=-1;
    private bool Coat=>clothes.Layer<=Clothing.Windbreaker || clothes.Hood;
    private bool Down=>clothes.Layer==Clothing.Parka;
    private bool Shorts=>clothes.Layer==Clothing.Summer;
    private bool Boots=>Down || clothes.SnowBoots || clothes.HasUmbrella || clothes.Hood;
    private void Shade(string p, int dark, int bright, float x0,float y0,float x1,float y1)
    {
        // Character paths use a common light direction, with cool ambient light at night.
        var a=Blend(dark,tint,ambience);
        var b=Blend(bright,tint,ambience*(sky.Landscape==null?.67f:.87f));
        if(sky.Landscape!=null)
        {
            if(sun.Side<-.14f)(x0,x1)=(x1,x0);
            b=Blend(b,rimColor,rimAmount);
            if(sky.Snow) a=Blend(a,0xABC9E5,sky.Night?.03f:.11f);
        }
        if(gradients.Count>450){foreach(var resource in gradients.Values)resource.Dispose();gradients.Clear();}
        if(!gradients.TryGetValue((a,b),out var brush))
        {
            brush=new CanvasLinearGradientBrush(device,C(a),C(b));
            gradients.Add((a,b),brush);
        }
        brush.StartPoint=new V(x0,y0);brush.EndPoint=new V(x1,y1);
        d.FillGeometry(PathFor(p),brush);
    }
    private static M Translate(float x,float y)=>M.CreateTranslation(x,y);
    private static M Between(V a,V b,float length,float width=1)
    {
        V delta=b-a;
        return M.CreateScale(width,delta.Length()/length)*M.CreateRotation(Atan2(-delta.X,delta.Y))*M.CreateTranslation(a);
    }
    private static V Joint(V a,V b,float first,float second,float bend)
    {
        // Two bone IK in the sagittal plane, with some flexion going into the depth axis.
        V dir=b-a;
        float len=Max(dir.Length(),.001f);
        dir/=len;
        float mid=Clamp((len*len+first*first-second*second)/(2*len),0,first);
        float offset=Sqrt(Max(0,first*first-mid*mid))*bend;
        return a+dir*mid+new V(dir.Y,-dir.X)*offset;
    }
    private static Fabric Palette(Outfit clothes)=>clothes.Hood?new(0x76441B,0xEB8D20,0xFFE16D,0xFFF2B6):clothes.Layer switch
        {
            Clothing.Parka => new(0x702A11,0xDD6016,0xFFA52B,0xFFF4AE),
            Clothing.Jacket=>new(0x441C26,0x9A2E2C,0xEA5C3D,0xFFD49E),
            Clothing.Windbreaker=>new(0x814119,0xEC9621,0xFFD24B,0xFFF1BB),
            Clothing.Shirt=>new(0x786556,0xDCC9A9,0xFFF5D9,0xFFFEF1),
            _=>new(0x902D27,0xE26045,0xFF9670,0xFFDFAC)
        };
    private static Fabric LegPalette(Outfit clothes)=>clothes.Layer==Clothing.Summer ? new(0x423930,0x866647,0xBA9870,0xF0D39D) :
            clothes.Layer==Clothing.Shirt ? new(0x132E38,0x29525B,0x497777,0x93B3A6) :
            new(0x101C2C,0x213141,0x435369,0x7A949E);
    private static Fabric MixFabric(Fabric a,Fabric b,float f)=>new(
        Blend(a.Deep,b.Deep,f),Blend(a.Base,b.Base,f),Blend(a.Lit,b.Lit,f),Blend(a.Edge,b.Edge,f));

    partial void Traveler()
    {
        double elapsed=field.Time-lastPoseTime;
        if(lastPoseTime<0 || elapsed<0 || elapsed>.48)Motion.Snap(sky,clothes,field,still);
        else Motion.Update(sky,clothes,field,elapsed,still);
        lastPoseTime=field.Time;
        var previous=Motion.PreviousDress;
        clothes=Motion.Wearing;
        // Clothes share the same skeleton even while their colours are being changed.
        float f=Round(Motion.Change*12)/12;
        fabric=MixFabric(Palette(previous),Palette(clothes),f);
        pants=MixFabric(LegPalette(previous),LegPalette(clothes),f);
        float sc=stage.PersonHeight/294f;
        root=M.CreateScale(sc)*Translate(stage.FootX,stage.FootY-147*sc)*world;
        breath=Motion.Breath;
        flutter=Motion.Roll;
        float shift=Motion.Hip.X,lift=Motion.Hip.Y;
        body=Motion.Body*root;
        face=Motion.Face*body;
        // Both soles stay pinned to the rock. The shoulders and pelvis take the movement.
        if(sky.Landscape!=null)CastShadow();
        d.Transform=root;
        for(int i=4;i>=1;i--) Oval(-17,145.3f,38+i*7,2+i*1.58f,C(0x051326,.115f),.045f);
        Oval(16,145,24,3.6f,C(0x08101C,.61f));
        Oval(-21,146,21,3.4f,C(0x08101C,.59f));
        Leg(false,shift,lift);
        Leg(true,shift,lift);
        if(clothes.HasUmbrella && Motion.Shaft>.001f) Umbrella();
        Arm(false);
        if(Down) ScarfTail(false);
        CoatBody();
        Head();
        if(Down && Motion.TailInFront) ScarfTail(true);
        if(Down) ScarfWrap();
        Pack();
        Arm(true);
        if(sky.Snow) SnowDust();
        if(sky.Temperature<3) ColdBreath();
        d.Transform=world;
    }

    private void Leg(bool near,float shift,float lift)
    {
        V start=new V((near?-8:9)+shift,-7+lift);
        V ankle=near?new(-24,129):new(16,128);
        V knee=Joint(start,ankle,72,69,near?.23f:.35f);
        var f=pants;
        int skin=near?0xCA784D:0x9B5036;
        int highlight=near?0xFFD19B:0xEAAA77;
        d.Transform=Between(start,knee,69,near?1.04f:.91f)*root;
        if(Shorts)
        {
            Shade("M -12 22 L 12 21 Q 13 49 7 71 Q 1 77 -8 72 L -12 22 Z",
                skin,highlight,-10,44,10,45);
            Shade("M -16 -7 Q 0 -19 16 -7 L 18 30 L 16 45 Q 2 48 -16 45 L -15 22 Z",
                f.Deep,f.Lit,-16,10,17,18);
            Fill("M -15 2 L 14 28 L -13 14 Z M -15 33 L 5 18 L -13 40 Z",f.Deep,.54f);
            Stroke("M -15 41 Q 1 45 16 41",f.Edge,1.3f,.78f);
            if(near)
            {
                Fill("M -13 14 L 2 15 L 2 29 L -12 28 Z",f.Base);
                Stroke("M -13 14 L 2 15 L 2 29 L -12 28 Z",f.Deep,1);
                Stroke("M -13 17 L 1 18",f.Edge,1);
            }
        }
        else
        {
            Shade("M -15 -5 Q -2 -17 16 -7 L 17 26 Q 15 43 11 58 L 13 62 L 10 69 Q 0 77 -11 69 L -10 55 L -15 40 Z",
                f.Deep,near?f.Lit:f.Base,-12,15,17,24);
            Fill("M 11 10 L -9 27 L 14 18 Z M -9 37 L 11 57 L -9 49 Z M -6 60 L 11 56 L -8 65 Z",f.Deep,.55f);
            Stroke("M 14 8 Q 16 39 9 57 L 11 62 M -3 53 L 9 58",f.Edge,1.55f,.6f);
            if(near)
            {
                Stroke("M -10 8 Q -6 44 -8 58",f.Lit,1.1f);
                Fill("M -12 17 L 3 19 L 1 33 L -10 34 Z",f.Base);
                Stroke("M -10 33 L 1 32 L 3 19 L -11 18",f.Deep,1.2f);
                Stroke("M -11 19 L 2 21",f.Edge,1.4f,.66f);
            }
        }
        d.Transform=Between(knee,ankle,62,near?1.05f:.93f)*root;
        if(Shorts)
        {
            Shade("M -8 -2 Q 0 -7 8 -1 L 6 21 L 4 57 L -5 57 Q -12 27 -10 14 Z",skin,highlight,-9,15,6,19);
            Stroke("M 7 4 L 4 42",0xFFDBA0,1.28f);
            Fill("M -8 41 L 6 41 L 7 60 L -8 60 Z",0xE1D6B9);
            Stroke("M -8 45 L 6 45 M -8 48 L 6 48",0x6D8387,1.54f);
        }
        else
        {
            Shade("M -11 -4 Q -1 1 10 -4 L 11 4 L 9 11 L 11 28 L 8 43 L 10 53 L 8 60 L -11 59 L -10 54 L -12 47 L -11 40 L -13 21 L -9 6 Z",
                f.Deep,near?f.Lit:f.Base,-9,17,10,19);
            Fill("M -10 1 L 10 4 L -9 7 Z M -10 21 L 8 40 L -10 34 Z M 8 39 L -10 43 L -9 52 Z M -9 50 L 9 46 L 9 52 Z",f.Deep,.85f);
            Stroke("M 9 5 L 5 9 L 10 24 L 7 41 L 10 46 M -7 39 L 4 36 M -9 54 L 5 51",f.Edge,1.21f,.69f);
        }
        d.Transform=M.CreateScale(near?.89f:1,1)*Translate(ankle.X,ankle.Y)*root;
        int leather=sky.Rain?0x152F39:0x563723,brown=sky.Rain?0x40868D:0xAE663A;
        if(Boots)
        {
            Shade("M -11 -17 L 11 -17 L 10 6 L -11 5 Z",leather,brown,-9,-10,11,-10);
            Stroke("M -12 -17 Q -2 -13 11 -17",sky.Rain?0xD6A849:0xEBC28B,4);
            Stroke("M -7 -12 L 6 -11 M -8 -8 L 7 -7 M -7 -4 L 6 -3",0x3F322A,2);
        }
        Shade("M -11 -4 L 9 -5 Q 10 2 22 5 C 27 6 29 9 28 14 L -12 14 Q -15 10 -11 -4 Z",
            leather,brown,-12,4,23,1);
        const string sole="M -13 12 Q 7 14 28 11 L 28 16 Q 16 19 -13 17 Z";
        Fill(sole,0x172029);
#if VERIFY
        if(PixelAudit.Enabled && M.Invert(world,out var local))footMarks.Add((sole,d.Transform*local));
#endif
        Stroke("M -12 12 L 9 12 Q 19 13 28 11",0xECC386,1.68f);
        Stroke("M 3 1 L 10 -1 M 6 4 L 14 2 M 10 7 L 19 4",0xD8B078,1.52f);
        Stroke("M -7 1 L -8 8 L 4 10",0x251C17,2);
        Stroke("M 19 5 Q 28 6 28 11",0xF9C988,1.42f);
    }
}
