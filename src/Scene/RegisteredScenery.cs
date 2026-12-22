using Microsoft.Graphics.Canvas.Geometry;
using Oblivious.Core;
using System.Numerics;
using static System.MathF;

namespace Oblivious;

internal sealed partial class LandscapePainter
{
    private ArtFrame view;
    private SunLight sun;
    private int rimColor;
    private float rimAmount;
    private int salt;
#if VERIFY
    public int DrawnStars, WaterMarks, Outside, People;
#endif
    private void RegisteredSky()
    {
        if(sky.Surface is not {} terrain)return;
        var plan=terrain.Plan;
        bool rural=plan.Setting is "forest" or "lake" or "open";
        salt=int.Parse(plan.Code)*211;
        float drift=(float)field.Drift;
        // Stars are attached to the panorama, not to the screen. Clouds are composited last.
        if(sky.Key is "night" or "cloudnight" && !sky.OpaqueCloud && sky.VisibilityKm>3)
        {
            // A campus and a remote mountain may both be painted as forest.
            // Their night-sky brightness is an independent artistic setting.
            float cloud=(sky.Key=="cloudnight"?.28f:1)*Smooth(((float)sky.VisibilityKm-3)/7);
            var (count,contrast)=plan.NightSky switch {
                "rural"=>(235,.94f), "suburb"=>(142,.79f), _=>(73,.58f) };
            if(light)count=(count+1)/2;
            Span<Vector2> occupied=stackalloc Vector2[count];
            int used=0;
            for(int i=0;i<count;i++)
            {
                float u=.18f+.82f*Random1(salt+i),v=.012f+.55f*Random1(i+87+salt);
                if(!terrain.Has(u,v,RegionKind.Clear))continue;
                // Separation is measured on the painting, not on the cropped
                // window. Panning must never reorder the neighbouring stars.
                var pixel=new Vector2(u*SurfaceData.W,v*SurfaceData.H);
                bool isolated=true;
                for(int j=0;j<used;j++)
                    if(Vector2.DistanceSquared(occupied[j],pixel)<42.25f){isolated=false;break;}
                if(!isolated)continue;
                occupied[used++]=pixel;
                float px=view.X(u),py=view.Y(v);
                if(px<0 || px>w || py<0 || py>h)continue;
                float scale=.38f+Random1(salt+433+i)*.73f,rx=scale*3;
                if(!terrain.Footprint(u,v,rx/view.Width,rx/view.Height,RegionKind.Clear))continue;
                float clear=VisibilityAt(px,py);
                if(clear<.15f)continue;
                float k=.5f+.5f*Sin(i*12.5f+t*(.46f+.43f*Random1(i*13)));
                float power=(.26f+.31f*k)*clear*cloud*contrast;
                if(power<.025f)continue;
                Dot(px,py,scale,C(0xE6F0FF,power));
                if(!light && scale>.87f)Glow(px,py,rx,rx,0xB3D8FF,power*.48f);
#if VERIFY
                DrawnStars++;
                if(PixelAudit.Enabled)particleMarks.Add(new(px,py,scale,scale,true,0));
                if(!StagePlan.Inside(plan.Sky,100*view.U(px),100*view.V(py)))Outside++;
#endif
            }
        }
        if(sky.Key=="fog" || sky.VisibilityKm<6 || sky.Rain || sky.Snow)
        {
            float a=(sky.Key=="fog"?.31f:.092f)*(sky.Night?.39f:1);
            Vapour(Max(430,w*.79f),view.Y(.56f)+h*.034f*Sin(t*.16f),h*.46f,t*4+drift*43,a);
            if(!light)Vapour(Max(450,w*.66f),view.Y(.69f),h*.38f,t*3+drift*57,a*.69f);
        }
        if(sky.Key is "cloud" or "overcast" or "cloudnight" or "dusk")
        {
            float a=sky.OpaqueCloud?.19f:sky.Key=="cloudnight"?.072f:.104f;
            Vapour(Max(430,w*.77f),view.Y(.156f),h*.42f,t*.86f+drift*29,a);
        }
        if(sun.Direct>.01f)
        {
            float k=.65f+.19f*Cos(t*.27f+drift*.37f);
            float px=stage.LightX,py=stage.LightY;
            if(terrain.Has(view.U(px),view.V(py),RegionKind.Sky))
            {
                Glow(px,py,h*.65f,h*.41f,0xFFDC95,.17f*k*sun.Direct);
                if(sky.Illumination==LightQuality.Detail && !light && rural && sky.VisibilityKm<15)
                {
                    // Diffuse light scattering in humid air. Test visibility down each ray.
                    for(int i=0;i<4;i++)
                    {
                        float x=px+(i-1.5f)*h*.073f;
                        for(int j=0;j<9;j++)
                        {
                            float sx=x-sun.Side*h*j*.035f,sy=py+j*h*.046f;
                            if(!terrain.Has(view.U(sx),view.V(sy),RegionKind.Sky))break;
                            Glow(sx,sy,h*.041f,h*.093f,0xFFE1B2,(9-j)*sun.Direct*k*.009f);
                        }
                    }
                }
            }
            if(!light && sky.Key=="cloud")
            {
                float x=w*(.54f+.41f*Sin(.18f*t+drift*.048f));
                Glow(x,h*.51f,w*.32f,h*.78f,0x0C254A,.092f);
            }
        }
        if(Flash>.001f && !still)
        {
            Glow(stage.LightX,h*.09f,w*.58f,h,0xD6D7FF,Flash*.4f);
            Glow(stage.LightX,h*.58f,w*.38f,h*.49f,0xCFCBFF,Flash*.16f);
        }
    }

    private void RegisteredWater()
    {
        if(sky.Surface is not {HasWater:true} terrain)return;
        float drift=(float)field.Drift, near=(float)field.Near;
        int waves=light?110:sky.Illumination==LightQuality.Detail?585:342;
        for(int i=0;i<waves;i++)
        {
            float u=Frac(Random1(salt+i*3+14)+drift*.007f+.0026f*Sin(.68f*t+i));
            if(u<ArtFrame.Seam+.025f)continue;
            float z=Frac(Random1(salt+i*7+54)+near*.014f+t*.005f);
            int x=Math.Clamp((int)(u*SurfaceData.W),0,SurfaceData.W-1);
            float start=terrain.SurfaceLine[x]/(float)SurfaceData.H;
            if(start>=1)continue;
            float v=float.Lerp(start,1,z);
            float px=view.X(u),py=view.Y(v);
            if(px<0 || px>w || py<0 || py>h)continue;
            float length=(1.1f+6*Random1(i+341))*(.43f+z)*(.78f+force);
            float alpha=Window(z,0,1,.12f)*VisibilityAt(px,py);
            float footprintY=sky.Rain && i%4==0 && !still?Max(1.6f,length*.19f+1.1f):1.6f;
            if(alpha<.01f || !terrain.Footprint(u,v,(length+1)/view.Width,footprintY/view.Height,RegionKind.Water))continue;
            float energy=Pow(.5f+.5f*Sin(t*(1.28f+.7f*Random1(i+749))+i*1.26f+drift*.28f),3);
            float power=sky.Night?.062f:.175f;
            int rgb=sky.Night?0x91BAD8:sky.Key=="dusk"?0xFFD69C:0xD9F1ED;
            int band=terrain.WaterBand?[SurfaceData.Index(u,v)]??0;
            var reflected=band>=8?default:terrain.Tint[band*SurfaceData.W+x];
            float intensity=Max(reflected.X,Max(reflected.Y,reflected.Z));
            if(intensity>.035f)
            {
                power+=intensity*.55f;
                reflected*=255/intensity;
                rgb=(Byte(reflected.X)<<16)|(Byte(reflected.Y)<<8)|Byte(reflected.Z);
            }
            else if(!sky.Night && sun.Direct>0)
                power+=sun.Direct*.35f*Smooth(1-Abs(px-stage.LightX)/(.11f*w));
            float strength=alpha*(.012f+power*energy);
            Oval(px,py,length,.38f+.57f*z,C(rgb,strength));
            if(sky.Rain && i%4==0 && !still)
                d.DrawEllipse(px,py,length,length*.19f,C(0xC2DBF2,strength),.6f);
#if VERIFY
            WaterMarks++;
            if(PixelAudit.Enabled)particleMarks.Add(new(px,py,length,.38f+.57f*z,false,sky.Rain && i%4==0 && !still?length*.19f:0));
            if(!StagePlan.Inside(terrain.Plan.Water,100*view.U(px),100*view.V(py)))Outside++;
#endif
        }
    }

    // Keep the traveller on the dominant bank throughout a cross-district fade.
    // Two different landings never share a figure or show a double exposure.
    // During a weather change the ground stays fixed and lighting interpolates.
    private void TravelerDuringBlend(SceneBlend mix,SceneWeather target)
    {
        SceneWeather on=target;
        float coverage=0;
        for(int i=0;i<mix.Count;i++)
        {
            if(mix.Weight(i)<.00001f)continue;
            float amount=0;
            var candidate=mix.At(i);
            for(int j=0;j<mix.Count;j++)
                if(candidate.Landscape?.Code==mix.At(j).Landscape?.Code)amount+=mix.Weight(j);
            if(amount<=coverage)continue;
            coverage=amount;
            on=candidate.Landscape?.Code==target.Landscape?.Code?target:candidate;
        }
        float opacity=Smooth((coverage-.50f)*2);
        bool previous=on.Landscape?.Code!=target.Landscape?.Code;
        SwitchPass(on);
        HasVisibleTraveler=!previous && opacity>.001f && stage.PersonHeight>0;
        if(opacity<=.001f || stage.PersonHeight<=0)
        {
            ResetPose();
            return;
        }
        // The new outfit must not be seen back on the old landing.
        if(previous)clothes=lastPoseTime>=0?Motion.Wearing:Outfit.Choose(on);
        float shadow=0,angle=0,height=0,forward=0,ambient=0,rim=0;
        Vector3 tintRgb=default,rimRgb=default;
        static Vector3 Rgb(int c)=>new((c>>16)&255,(c>>8)&255,c&255);
        static int ColorOf(Vector3 c)=>(Byte(c.X+.5f)<<16)|(Byte(c.Y+.5f)<<8)|Byte(c.Z+.5f);
        for(int i=0;i<mix.Count;i++)
        {
            if(mix.At(i).Landscape?.Code!=on.Landscape?.Code || mix.Weight(i)<.00001f)continue;
            float weight=mix.Weight(i)/coverage;
            SwitchPass(mix.At(i));
            LocalLight();
            tintRgb+=Rgb(tint)*(weight*ambience);
            rimRgb+=Rgb(rimColor)*(weight*rimAmount);
            ambient+=weight*ambience;
            rim+=weight*rimAmount;
            angle+=sun.Side*weight*sun.Direct;
            height+=sun.Elevation*weight*sun.Direct;
            forward+=sun.Forward*weight*sun.Direct;
            shadow+=sun.Direct*weight;
        }
        SwitchPass(on);
        ambience=ambient;
        rimAmount=rim;
        if(ambient>.00001f)tint=ColorOf(tintRgb/ambient);
        if(rim>.00001f)rimColor=ColorOf(rimRgb/rim);
        if(shadow>.00001f)sun=sun with {Direct=shadow,Side=angle/shadow,Elevation=height/shadow,Forward=forward/shadow};
        else sun=sun with {Direct=0};
        using(var part=d.CreateLayer(opacity))DrawTraveler(true);
    }

    private void LocalLight()
    {
        rimAmount=0;
        if(sky.Surface is not {} terrain)return;
        float u=view.U(stage.FootX), v=view.V(stage.FootY);
        int j=SurfaceData.Index(u,v);
        float shade=Clamp(.69f-terrain.Luminance[j],0,.54f);
        float leaves=terrain.LeafShade?[j]/255f??0;
        if(leaves>0)
        {
            shade=Min(.92f,shade+leaves*sun.Direct*.64f);
            sun=sun with {Direct=sun.Direct*(1-leaves*.85f)};
        }
        int column=j%SurfaceData.W;
        float power=0;
        Vector3 local=default;
        for(int x=Math.Max(0,column-52);x<=Math.Min(SurfaceData.W-1,column+52);x+=2)
        {
            float e=terrain.Emitter[x]*(1-Abs(x-column)/54f);
            if(e>power){power=e;local=terrain.Radiance[x];}
        }
        // The clothing palette, bare skin and hair share the exposure of the local ground.
        rimColor=sky.Key=="dusk"?0xFFD79D:sky.Night?0x7693B6:0xFBE7C0;
        if(sky.Night)
        {
            int reflected=(Byte(255*local.X)<<16)|(Byte(255*local.Y)<<8)|Byte(255*local.Z);
            tint=Blend(0x0A1C38,reflected,.117f*power);
            ambience=Clamp(.754f+shade*.15f-power*.076f,.62f,.82f);
            rimColor=Blend(rimColor,reflected,power);
            rimAmount=.022f+.094f*power;
        }
        else
        {
            if(ambience<.07f){ambience=.076f;tint=0x546859;}
            ambience+=shade*.31f;
            if(sky.Key=="dusk"){ambience+=.086f;tint=0x653E57;}
            if(clothes.HasUmbrella)ambience+=.05f;
            ambience+=Max(0,sun.Forward)*sun.Direct*.086f;
            rimAmount=.088f*sun.Direct;
        }
        if(Flash>.01f && !still){ambience*=1-.54f*Flash; rimColor=0xE3E8FF;rimAmount=.32f*Flash;}
        // Quantize cached gradients so moving the cursor or wind cannot create unlimited brushes.
        ambience=Round(ambience*48)/48;
        rimAmount=Round(rimAmount*48)/48;
    }

    private void DrawTraveler(bool mixed=false)
    {
        if(!mixed)LocalLight();
        if(sky.Surface is not {} terrain){Traveler();return;}
        var plan=terrain.Plan;
#if VERIFY
        float v=view.V(stage.FootY);
        People++;
        for(int p=-14;p<=16;p++)
        {
            float foot=view.U(stage.FootX+stage.PersonHeight*p*.01f);
            if(!StagePlan.Inside(plan.Floor,foot*100,v*100) || StagePlan.Inside(plan.Water,foot*100,v*100))Outside++;
        }
#endif
        if(plan.Front is not {Length:>0}) { Traveler(); return; }
        using var builder=new CanvasPathBuilder(device);
        builder.SetFilledRegionDetermination(CanvasFilledRegionDetermination.Alternate);
        builder.BeginFigure(0,0);builder.AddLine(w,0);builder.AddLine(w,h);builder.AddLine(0,h);builder.EndFigure(CanvasFigureLoop.Closed);
        foreach(var poly in plan.Front)
        {
            builder.BeginFigure(view.X(poly[0]*.01f),view.Y(poly[1]*.01f));
            for(int p=2;p<poly.Length;p+=2)builder.AddLine(view.X(poly[p]*.01f),view.Y(poly[p+1]*.01f));
            builder.EndFigure(CanvasFigureLoop.Closed);
        }
        using var geometry=CanvasGeometry.CreatePath(builder);
        using(var cut=d.CreateLayer(1,geometry))Traveler();
    }

    private void CastShadow()
    {
        if(sky.Surface is not {} terrain || sun.Direct<.01f ||
            terrain.Plan.Bearing<0 || terrain.Plan.Floor.Length==0)return;
        float size=stage.PersonHeight;
        // Project the current pose onto a local ground plane. Foreshortening
        // compresses depth, but the projected soles use their exact anchors.
        float sc=size/294f;
        float length=1/Max(.54f,sun.Elevation+.18f);
        float dx=-sun.Side*length,dy=sun.Forward*length*.60f;
        Vector2 Project(Vector2 p)=>new(p.X+dx*(147-p.Y),dy*(147-p.Y));
        Vector2 shoulder=Project(Vector2.Transform(new Vector2(0,-86),Motion.Body));
        Vector2 hip=Project(Motion.Hip);
        Vector2 head=Project(Vector2.Transform(Vector2.Transform(new Vector2(0,-25),Motion.Face),Motion.Body));
        var ankle1=new Vector2(-22,0);
        var ankle2=new Vector2(17,0);
        var wrist=Project(Motion.NearWrist);
        var bag=Project(Vector2.Transform(new Vector2(-29,-59),Motion.Body));
        var ink=C(0x091B37);
        d.Transform=world;
        // Shadows stop at the edge of the terrace, including cut-outs for rails.
        using var floor=ShadowClip(terrain.Plan);
        int copies=light?1:sky.Illumination==LightQuality.Detail?5:3;
        for(int pass=0;pass<copies;pass++)
        {
            float blur=copies==1?.33f:pass/(copies-1f);
            float amount=(.34f-.17f*blur)*sun.Direct/copies;
            using var layer=d.CreateLayer(amount,floor);
            d.Transform=Matrix3x2.CreateScale(sc,.205f*sc)*Matrix3x2.CreateTranslation(stage.FootX,stage.FootY)*world;
            float feather=blur*18;
            d.DrawLine(ankle1,hip,ink,17+feather,round);
            d.DrawLine(ankle2,hip,ink,17+feather,round);
            d.DrawLine(shoulder,hip,ink,46+feather,round);
            d.DrawLine(shoulder,bag,ink,36+feather,round);
            d.DrawLine(shoulder,wrist,ink,20+feather,round);
            d.DrawLine(shoulder,head,ink,27+feather,round);
            d.FillCircle(head,24+feather*.55f,ink);
            if(clothes.SunHat && Motion.HatSize>.1f)
                d.FillEllipse(head,41+feather*.5f,12+feather*.48f,ink);
            d.Transform=world;
        }
    }

    private CanvasGeometry ShadowClip(StagePlan plan)
    {
        CanvasGeometry Shape(float[][] zones)
        {
            using var path=new CanvasPathBuilder(device);
            foreach(var poly in zones)
            {
                path.BeginFigure(view.X(poly[0]*.01f),view.Y(poly[1]*.01f));
                for(int i=2;i<poly.Length;i+=2)path.AddLine(view.X(poly[i]*.01f),view.Y(poly[i+1]*.01f));
                path.EndFigure(CanvasFigureLoop.Closed);
            }
            return CanvasGeometry.CreatePath(path);
        }
        var result=Shape(plan.Floor);
        foreach(var set in new[] {plan.Water,plan.Front,plan.Barrier})
        {
            if(set==null || set.Length==0)continue;
            using var blockers=Shape(set);
            var clipped=result.CombineWith(blockers,Matrix3x2.Identity,CanvasGeometryCombine.Exclude);
            result.Dispose();
            result=clipped;
        }
        return result;
    }
}
