using System.Numerics;
using static System.MathF;
using V=System.Numerics.Vector2;
using M=System.Numerics.Matrix3x2;

namespace Oblivious.Core;

internal enum HandProp { None, SunHat, Umbrella }
internal enum GestureKind { Rest, LightTouch, Brace, RemoveHat, PutOnHat, CarryUmbrella, FoldUmbrella, Collar, BrushSnow }

// A critically damped response with an analytic step. Target changes never reset velocity.
internal struct Follower
{
    public float Value { get; private set; }
    public float Speed { get; private set; }
    public void Set(float x) { Value=x; Speed=0; }
    public void Follow(float target,float omega,float dt)
    {
        float error=Value-target, b=Speed+omega*error, decay=Exp(-omega*dt);
        Value=target+(error+dt*b)*decay;
        Speed=(Speed-omega*dt*b)*decay;
    }
}

internal readonly record struct ArmPose(V Shoulder,V Elbow,V Wrist,float HandAngle,float Curl)
{
    public static ArmPose Solve(V shoulder,V target,float curl,float wristTwist,float contact=0,float contactAngle=0)
    {
        const float upper=49,lower=44;
        V delta=target-shoulder;
        var unit=delta.LengthSquared()>.0001f ? V.Normalize(delta) : V.UnitY;
        float reach=Clamp(delta.Length(),upper-lower+.5f,upper+lower-.55f);
        V wrist=shoulder+unit*reach;
        float along=(reach*reach+upper*upper-lower*lower)/(2*reach);
        float offset=Sqrt(Max(0,upper*upper-along*along));
        // The pole stays on the anatomically valid side throughout the entire gesture.
        V elbow=shoulder+unit*along+new V(-unit.Y,unit.X)*offset;
        float angle=Atan2(elbow.X-wrist.X,wrist.Y-elbow.Y)+wristTwist;
        if(contact>0) angle+=Atan2(Sin(contactAngle-angle),Cos(contactAngle-angle))*contact;
        return new(shoulder,elbow,wrist,angle,curl);
    }
    private static float Clamp(float v,float min,float max)=>Math.Clamp(v,min,max);
}

/// <summary>
/// Independent of XAML and frame rate. All joint coordinates are in local character units.
/// The same pose is sampled by the Win2D renderer and by the deterministic motion checks.
/// </summary>
internal sealed partial class TravelerMotion
{
    private float time,breathing,breathPhase,blinkAge=10,blinkDuration,blinkDue,lookDue,lookEnd,lookTarget;
    private float focusAge=30,rearmTime,holdUntil,previousWind,slowWind,peak,relaxAge=10,gripAge=10;
    private float weightDue,weightGoal,gestureDue,incidentalClock=20,incidentalLength;
    private float dressAge=20,candidateAge,garmentAge,scarfDelay,nextFlurry,brushAge=30,dustAge=20;
    private float travel,reach,open,collarForce;
    private bool initialized,armed,gripping,heavy,brushing,contactMade,pendingDoff,scarfForward;
    private uint seed=217583;
    private HandProp pending,wanted;
    private Outfit request;
    private string? lastSky;
    private float reachPhase,snowAge;
    private Follower strap,brushFlick,arcWidth,pressure,leanWind,turn,eyes,tilt,pivot,weight,ponytail,hem,pack,blinkSquint,
        nearRaise,reachFollow,posture,scarfSide,clothResponse,lookHeight;
    public HandProp Prop { get; private set; }
    public Outfit Wearing {get; private set;}
    public Outfit PreviousDress {get; private set;}
    public GestureKind Gesture {get; private set;}
    public M Body {get;private set;}
    public M Face {get;private set;}
    public M Hat {get;private set;}
    public ArmPose Far {get;private set;}
    public ArmPose Near {get;private set;}
    public V FarWrist=>V.Transform(Far.Wrist,Body);
    public V NearWrist=>V.Transform(Near.Wrist,Body);
    public V Brim=>V.Transform(new V(35,-35),Hat);
    public V Finger=>Far.Wrist+V.TransformNormal(new V(0,9),M.CreateRotation(Far.HandAngle));
    public V Hip=>Body.Translation;
    public V UmbrellaGrip=>Far.Wrist;
    public float UmbrellaTilt {get;private set;}
    public float Canopy=>Smooth((open-.36f)/.64f);
    public float Shaft=>Smooth(open/.48f);
    public float HatSize=>Smooth(travel/.31f);
    public float HatSeat=>travel;
    public float Grip=>Prop==HandProp.SunHat?reach:0;
    public float Wipe=>brushing ? nearRaise.Value : 0;
    public float NearLift=>nearRaise.Value;
    public float Breath=>breathing;
    public float Exhale=>Frac(breathPhase/Tau+.06f);
    public float Roll=>hem.Value;
    public float Hair=>ponytail.Value;
    public float PackShift=>pack.Value;
    public float Look=>eyes.Value;
    public float LookY=>lookHeight.Value;
    public float Blink {get;private set;}
    public float Squint=>blinkSquint.Value;
    public float SnowLoad=>Smooth((snowAge-.18f)/4);
    public float DustAge=>dustAge;
    public V DustOrigin {get;private set;}
    public float ScarfBend=>scarfSide.Value;
    public bool TailInFront=>scarfForward;
    public float Change=>Smooth(dressAge/.39f);
    public int TouchCount {get;private set;}
    public int BrushCount {get;private set;}
    public int PropChanges {get;private set;}
    public float NightCalm {get;private set;}
    private static float Frac(float v)=>v-Floor(v);
    private static float Smooth(float v) {v=Math.Clamp(v,0,1);return v*v*(3-2*v);}
    private static float Move(float v,float end,float step)=>v+Math.Clamp(end-v,-step,step);
    private static float Bell(float x,float middle,float width)
    { float u=(x-middle)/width;return Exp(-u*u); }
    private float Pick(float lo,float hi)
    {
        seed^=seed<<13;seed^=seed>>17;seed^=seed<<5;
        return float.Lerp(lo,hi,(seed&0xffffff)/16777216f);
    }
    private static HandProp From(Outfit outfit)=>outfit.HasUmbrella ? HandProp.Umbrella :
        outfit.SunHat ? HandProp.SunHat : HandProp.None;

    // Called on first draw, when motion is disabled, or when resuming after a hidden scene.
    public void Snap(SceneWeather sky,Outfit clothes,WindField wind,bool still)
    {
        initialized=true;
        Wearing=PreviousDress=request=clothes;
        wanted=pending=Prop=From(clothes);
        candidateAge=garmentAge=0;
        focusAge=gripAge=relaxAge=blinkAge=incidentalClock=dressAge=dustAge=20;
        lastSky=sky.Key;
        gripping=brushing=contactMade=pendingDoff=false;
        strap.Set(0);snowAge=8;
        travel=clothes.SunHat?1:0;open=clothes.HasUmbrella?1:0;
        reachPhase=reach=0;reachFollow.Set(0);arcWidth.Set(42);nearRaise.Set(0);brushFlick.Set(0);collarForce=0;
        armed=true;rearmTime=-1;
        slowWind=previousWind=wind.Wind.Length()*3.6f;
        time=0;breathPhase=.4f;blinkDue=Pick(1.2f,3.3f);lookDue=Pick(.7f,2.8f);
        weightDue=Pick(.6f,2.3f);weightGoal=lookTarget=lookEnd=0;
        gestureDue=Pick(5.1f,9.5f);nextFlurry=Pick(4.4f,6.8f);brushAge=20;
        NightCalm=sky.Night ? .58f:1;
        float p=Smooth((previousWind-4)/34f);
        pressure.Set(p);leanWind.Set(wind.Side);posture.Set(sky.Rain?1:0);
        ponytail.Set(wind.Side);hem.Set(wind.Side);scarfSide.Set(wind.Side);
        scarfForward=wind.Side<.19f;scarfDelay=0;
        pack.Set(0);pivot.Set(0);eyes.Set(0);turn.Set(0);tilt.Set(0);
        blinkSquint.Set(sky.Key=="fog"?.35f:0);lookHeight.Set(0);weight.Set(0);
        clothResponse.Set(1);
        Blink=0;
        Gesture=clothes.HasUmbrella?GestureKind.CarryUmbrella:GestureKind.Rest;
        SolvePose(sky,wind,still);
    }

    public void Update(SceneWeather sky,Outfit outfit,WindField wind,double seconds,bool still=false)
    {
        if(!initialized||still) { Snap(sky,outfit,wind,still);return; }
        if(!(seconds>0) || !double.IsFinite(seconds))return;
        // Integrate short substeps so release events and bone contacts survive a delayed frame.
        int n=Math.Clamp((int)Math.Ceiling(seconds*90),1,36);
        float dt=(float)Math.Min(.4,seconds)/n;
        for(int step=0;step<n;step++) Advance(sky,outfit,wind,dt);
        SolvePose(sky,wind,false);
    }

    private void Advance(SceneWeather sky,Outfit outfit,WindField wind,float dt)
    {
        time+=dt;gripAge+=dt;focusAge+=dt;relaxAge+=dt;blinkAge+=dt;
        incidentalClock+=dt;dustAge+=dt;snowAge+=dt;brushAge+=dt;dressAge+=dt;
        float speed=wind.Wind.Length()*3.6f;
        float gust=speed*wind.Gust(.2f);
        float drive=float.Lerp(speed,gust,.57f);
        float rise=(speed-previousWind)/dt;
        slowWind+=(drive-slowWind)*(1-Exp(-dt*.82f));
        if(lastSky!=sky.Key)
        {
            lastSky=sky.Key;lookDue=time+Pick(.27f,.76f);
            if(sky.Snow){nextFlurry=time+Pick(3,5.2f);snowAge=0;dustAge=12;}
            if(!sky.Snow)brushing=false;
            gestureDue=time+Pick(2.8f,6.6f);
        }
        NightCalm=Move(NightCalm,sky.Night?.58f:1,dt*.79f);
        UpdateWardrobe(sky,outfit,dt);
        WindReaction(sky,speed,drive,rise,(float)wind.Time);
        MoveProp(dt);
        IdleGesture(sky,dt);
        Act(sky,wind,speed,drive,dt);
        previousWind=speed;
    }

    private void UpdateWardrobe(SceneWeather sky,Outfit outfit,float dt)
    {
        var desired=From(outfit);
        if(desired!=pending) { pending=desired;candidateAge=0; }
        if(outfit!=request){request=outfit;garmentAge=0;}
        candidateAge+=dt;garmentAge+=dt;

        // Only the accessory is debounced. The weather reading is never delayed.
        bool hatThreshold=sky.Key is "day" or "cloud" && outfit.Layer>=Clothing.Shirt && sky.Uv>=4 &&
            (Prop==HandProp.SunHat || desired==HandProp.SunHat);
        bool umbrellaThreshold=sky.Key=="rain" && (Prop==HandProp.Umbrella || Wearing.Hood);
        float wait=(hatThreshold || umbrellaThreshold)?.60f:.10f;
        if(candidateAge>=wait || sky.Key=="storm")wanted=pending;
        // Never stow an item in the middle of a short reversal if we have not picked it up yet.
        if(Prop==pending && !pendingDoff)wanted=Prop;
        if(Prop==HandProp.None && wanted!=HandProp.None && pending==wanted && nearRaise.Value<.12f)
        {
            Prop=wanted;PropChanges++;
            if(Prop==HandProp.SunHat){travel=0;reachPhase=reach=1;reachFollow.Set(1);armed=true;}
            if(Prop==HandProp.Umbrella)open=0;
        }
        if(garmentAge<.095f)return;
        bool takingOff=Prop!=wanted;
        if(takingOff && (Prop==HandProp.SunHat && travel>.22f || Prop==HandProp.Umbrella && open>.24f))return;
        if(Prop==HandProp.None && wanted!=pending && (hatThreshold || umbrellaThreshold))return;
        var next=outfit with { HasUmbrella=Prop==HandProp.Umbrella, SunHat=Prop==HandProp.SunHat,
            Hood=outfit.Hood && (Prop!=HandProp.Umbrella || open<.24f) };
        if(next.Layer!=Wearing.Layer || next.Hood!=Wearing.Hood || next.SnowBoots!=Wearing.SnowBoots)
        {
            PreviousDress=Wearing; dressAge=0;clothResponse.Set(0);
            if(next.Hood && !Wearing.Hood)gestureDue=time+.32f;
        }
        Wearing=next;
    }

    private void WindReaction(SceneWeather sky,float speed,float drive,float rise,float fieldTime)
    {
        if(speed<14 || drive<15.5f)armed=true;
        bool arriving=rise>5 && speed>=16;
        bool pulse=drive>21 && drive-slowWind>3.8f;
        bool actualWind=speed>13.5f && sky.Speed>=14;
        bool free=Prop==HandProp.SunHat && wanted==Prop && !pendingDoff && travel>.999f;
        if(!gripping && actualWind && free && time>rearmTime &&
            ((armed&&(drive>=19 || arriving || speed>=22)) || pulse && relaxAge>7.4f))
        {
            gripping=true; armed=false; gripAge=focusAge=0;
            peak=drive;heavy=sky.Speed>=28 || drive>=25;
            holdUntil=time+(heavy?Pick(3.3f,5.32f):Pick(1.45f,2.43f));
            incidentalClock=25;blinkDue=time+Pick(.03f,.083f);TouchCount++;
        }
        if(gripping)
        {
            peak=Max(peak,drive);
            if(!heavy && peak>26){heavy=true;holdUntil=Max(holdUntil,time+1.72f);}
            if(!free || time>=holdUntil || (gripAge>.82f && (speed<14.8f || !actualWind)))
            {
                gripping=false;relaxAge=0;rearmTime=time+Pick(2.3f,4.2f);
            }
        }
        // A gust can still cause a glance or a weight shift without a prop.
        if(focusAge>2.9f && !free && (arriving || pulse && drive>27) && speed>15)
        {focusAge=0;blinkDue=time+.08f;}
        if(sky.Key=="storm" && focusAge>2 && windFlash(fieldTime)>.67f) { focusAge=0;blinkDue=time+.14f; }
        static float windFlash(float t)=>Pow(Max(0,Sin(.51f*t+.17f*Sin(.96f*t))),30);
    }

    private void MoveProp(float dt)
    {
        bool returning=Prop!=wanted || pendingDoff;
        switch(Prop)
        {
            case HandProp.SunHat:
                if(travel<1 && !returning)
                {
                    Gesture=GestureKind.PutOnHat;
                    travel=Min(1,travel+dt/1.04f);
                    if(travel>=1){relaxAge=0;reachFollow.Set(1);}
                }
                else
                {
                    if(returning)Gesture=GestureKind.RemoveHat;
                    else Gesture=gripping?(heavy?GestureKind.Brace:GestureKind.LightTouch):GestureKind.Rest;
                    float goal=returning || gripping && gripAge>(heavy?.155f:.19f) || relaxAge<.155f ? 1:0;
                    reachPhase=Move(reachPhase,goal,dt/(returning?.50f:goal>.5f?(heavy?.60f:.69f):.81f));
                    arcWidth.Follow(gripping||returning ? (heavy?47:42):36,9,dt);
                    reachFollow.Follow(Smooth(reachPhase),30,dt);
                    reach=Math.Clamp(reachFollow.Value,0,1);
                    if(returning && (pendingDoff || reach>.99975f))
                    {
                        pendingDoff=true;
                        reachPhase=reach=1;travel=Max(0,travel-dt/.84f);
                        if(travel<=0)Stow();
                    }
                }
                break;
            case HandProp.Umbrella:
                Gesture=returning?GestureKind.FoldUmbrella:GestureKind.CarryUmbrella;
                open=Move(open,returning?0:1,dt/(returning?.91f:1.1f));
                if(open<=0)Stow();
                break;
            default:
                Gesture=GestureKind.Rest;
                break;
        }
        Wearing=Wearing with {SunHat=Prop==HandProp.SunHat,HasUmbrella=Prop==HandProp.Umbrella};
    }
    private void Stow()
    {
        Prop=HandProp.None;PropChanges++;
        travel=open=reachPhase=reach=0;reachFollow.Set(0);pendingDoff=false;
        relaxAge=gripAge=20;gripping=false;
    }
}

