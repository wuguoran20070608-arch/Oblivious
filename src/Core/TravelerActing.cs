using static System.MathF;
using V=System.Numerics.Vector2;
using M=System.Numerics.Matrix3x2;

namespace Oblivious.Core;

internal sealed partial class TravelerMotion
{
    private void IdleGesture(SceneWeather s,float dt)
    {
        bool handBusy=Prop==HandProp.Umbrella || wanted==HandProp.Umbrella ||
            Prop==HandProp.SunHat && (travel<1 || gripping || reach>.035f || wanted!=Prop);
        if(handBusy || !s.Snow && brushing)incidentalClock=20;
        bool permitted=!handBusy && !gripping && reach<.035f && incidentalClock>incidentalLength+1;
        if(permitted && s.Snow && time>=nextFlurry)
        {
            incidentalClock=0;incidentalLength=2.47f;collarForce=1;
            brushing=true;contactMade=false;brushAge=0;nextFlurry=time+Pick(11.5f,19.6f);
        }
        else if(permitted && !s.Snow && time>gestureDue)
        {
            // Tuck a collar, or rest the thumb on the pack strap. Never raise two arms together.
            brushing=false;
            bool warm=Wearing.Layer>=Clothing.Shirt && !Wearing.Hood;
            collarForce=warm?Pick(.54f,.69f):1;
            incidentalClock=0;
            incidentalLength=warm?Pick(2.1f,3.4f):Pick(2.48f,3.3f);
            gestureDue=time+Pick(warm?16f:10f,warm?27f:20f)/NightCalm;
        }
        float lift=Smooth(incidentalClock/.62f)*(1-Smooth((incidentalClock-incidentalLength+.79f)/.79f));
        nearRaise.Follow(handBusy?0:lift*collarForce,handBusy?9.6f:12,dt);
        strap.Follow(collarForce<.8f && !brushing ? lift:0,10f,dt);
        brushFlick.Follow(brushing?Smooth((brushAge-.89f)/.39f)*(1-Smooth((brushAge-1.46f)/.48f)):0,21,dt);
        if(nearRaise.Value>.02f && !handBusy)
            Gesture=brushing ? GestureKind.BrushSnow : GestureKind.Collar;
    }

    private void Act(SceneWeather s,WindField wind,float speed,float drive,float dt)
    {
        float gust=wind.Gust(.26f);
        bool fog=s.Key=="fog";
        bool stargaze=s.Key is "night" or "cloudnight";
        bool sunrise=s.Key=="dusk";
        bool storm=s.Key=="storm";
        float intent=Smooth((drive-5)/31);
        pressure.Follow(intent,7.7f,dt);
        leanWind.Follow(wind.Side*gust,7,dt);
        posture.Follow(storm?1.3f:s.Rain?.75f:fog?.34f:s.Snow?.49f:0,5.1f,dt);
        clothResponse.Follow(1,8,dt);
        if(time>=weightDue)
        {
            weightDue=time+Pick(3.8f,7.4f);
            weightGoal=weightGoal<0 ? Pick(2,5.3f):Pick(-5.4f,-1.8f);
        }
        if(time>=lookDue)
        {
            // Longer upward holds at dusk. In fog, search the middle distance and squint.
            lookTarget=fog ? Pick(-.23f,.5f) : sunrise?Pick(-1.02f,-.46f) :
                stargaze?Pick(-1.35f,-.62f):s.Snow?Pick(-.38f,.84f):s.Rain?Pick(.11f,.79f):
                Pick(0,1)<.41f?Pick(-1.05f,-.42f):Pick(.27f,1.08f);
            lookEnd=time+(sunrise||fog?Pick(2.1f,4.82f):Pick(1.42f,3.52f));
            lookDue=lookEnd+Pick(1.3f,4.7f)/NightCalm;
            if(Abs(lookTarget)>.78f && blinkAge>1.2f)blinkDue=time+Pick(.06f,.23f);
        }
        float look=time<lookEnd ? lookTarget : 0;
        float startle=Bell(focusAge,.22f,.185f)+.32f*Bell(focusAge,.63f,.35f);
        float underHat=gripping?Smooth(gripAge/.54f):0;
        float checking=brushing?nearRaise.Value:nearRaise.Value*.54f;
        float attention=look*.96f+.81f*checking+startle*.63f-.33f*underHat;
        eyes.Follow(look*.84f-.56f*checking+.68f*startle,32,dt);
        lookHeight.Follow(attention,28,dt);
        turn.Follow(eyes.Value,10,dt);
        tilt.Follow(attention,7.2f,dt);
        blinkSquint.Follow((fog?.39f:storm?.21f:0)+.22f*pressure.Value,10,dt);
        if(time>=blinkDue)
        {
            blinkDuration=Pick(.157f,.247f)*(s.Night?1.17f:1);
            blinkAge=0;blinkDue=time+Pick(2.39f,6.12f);
            if(Pick(0,1)<.099f)blinkDue=time+Pick(.34f,.5f);
        }
        float phase=blinkAge/Max(.1f,blinkDuration);
        Blink=Smooth(phase/.39f)*(1-Smooth((phase-.47f)/.53f));
        breathPhase+=dt*(1.51f+.16f*Sin(time*.52f)+pressure.Value*.21f+(s.Snow?.18f:0))*float.Lerp(.88f,1,NightCalm);
        breathing=NightCalm*(1.26f*Sin(breathPhase)+.31f*Sin(2*breathPhase-.72f))-.42f*startle;
        float brace=gripping && heavy?1:0;
        weight.Follow(weightGoal*NightCalm+2.1f*turn.Value,3.84f,dt);
        pivot.Follow(2.3f*brace-3.7f*startle-.8f*checking,10,dt);

        // A lagged drive for hair, the lighter shirt hem, and the heavier backpack.
        float ripple=Sin(2.03f*time-.72f)+.35f*Sin(3.94f*time);
        float side=wind.Side*gust;
        float cloth=side+(.084f+.14f*wind.Power)*ripple+.29f*wind.Depth*Sin(time*1.4f-.8f);
        hem.Follow(cloth-.021f*pivot.Speed,8.5f,dt);
        ponytail.Follow(side+.24f*wind.Depth*Cos(time*1.8f)-.075f*tilt.Speed-.027f*pivot.Speed+
            ripple*(.068f+.16f*wind.Power),6.8f,dt);
        pack.Follow(.25f*side+.17f*breathing-.028f*weight.Speed-.034f*pivot.Speed,5.35f,dt);
        scarfSide.Follow(wind.Side,4.6f,dt);
        // Only the end of the scarf can pass behind the torso. Ignore short oscillations.
        bool switchSide=scarfForward ? scarfSide.Value>.34f:scarfSide.Value<.08f;
        scarfDelay=switchSide?scarfDelay+dt:0;
        if(scarfDelay>.27f){scarfForward=!scarfForward;scarfDelay=0;}
    }

    private void SolvePose(SceneWeather s,WindField field,bool still)
    {
        float startle=Bell(focusAge,.35f,.224f);
        float recovering=Bell(relaxAge,.55f,.34f);
        float force=pressure.Value,side=leanWind.Value;
        float adjust=4*clothResponse.Value*(1-clothResponse.Value);
        float lift=.48f*breathing+.71f*Sin(time*.79f)*NightCalm+3.25f*startle+
            force*1.9f+1.13f*posture.Value+1.32f*recovering+.87f*adjust;
        float shift=weight.Value+pivot.Value+.94f*Sin(time*.95f)*NightCalm+.86f*side;
        float lean=.012f+.012f*breathing+.017f*Cos(.74f*time)*NightCalm+.011f*tilt.Value
            -.111f*side+.037f*posture.Value+.042f*startle-.026f*recovering+.026f*nearRaise.Value;
        Body=M.CreateRotation(lean)*M.CreateTranslation(shift,lift);
        // Head, gaze and torso have separate pivots and time constants.
        float pitch=-.076f+.025f*Sin(time*.76f)*NightCalm+.157f*tilt.Value+.058f*force+
            .069f*startle-.056f*recovering+.041f*posture.Value;
        Face=M.CreateRotation(pitch)*M.CreateTranslation(5.1f+1.94f*turn.Value+1.25f*posture.Value,
            -101-breathing+1.48f*startle+1.48f*adjust);
        float sleeve=nearRaise.Value;
        float curl=0,contact=0,angle=0;
        float recoil=Max(0,relaxAge-.7f);
        float tail=Sin(recoil*8.1f)*Exp(-recoil*3.46f);
        float motion=2.24f*Sin(time*1.21f-.56f)*NightCalm-.32f*weight.Speed;
        V rest=new(24.5f+motion-6.42f*tail+2.32f*side,5+.55f*breathing);
        V shoulder=new(13,-83-breathing);
        V wrist=rest;
        float twist=.065f*Sin(.934f*time-.3f)*NightCalm;
        M brimTilt=M.CreateRotation(.038f*hem.Value*(1-.81f*reach),new V(1,-30))*Face;
        Hat=brimTilt;
        if(Prop==HandProp.SunHat)
        {
            float seated=Smooth(travel),r=reach;
            float arc=Sin(PI*r);
            float carrying=Sin(PI*seated);
            float anticipation=Bell(gripAge,.14f,.107f);
            shoulder+=new V(r*3.8f+arc*2.18f+carrying*5,-r*4.3f-arc*2.2f-carrying*3);
            float rot=Atan2(brimTilt.M12,brimTilt.M11);
            angle=2.63f+rot;
            V finger=V.Transform(new V(35,-35),brimTilt);
            V target=finger-V.TransformNormal(new V(0,9),M.CreateRotation(angle));
            V hand=V.Lerp(rest,target,r);
            float width=arcWidth.Value;
            hand+=new V(width*arc-3.46f*anticipation*(1-r),-.8f*arc);
            float clearBrim=Smooth((seated-.63f)/.37f);
            if(travel<1)
            {
                // Bring the hat along the outside of the face and settle the crown onto the head.
                float u=Smooth(seated/.84f);
                hand=V.Lerp(rest,target,u)+new V(51*Sin(PI*u)+22*Sin(PI*clearBrim),-13*Sin(PI*clearBrim));
                angle+=.61f*(1-seated);
            }
            wrist=hand;
            curl=Smooth((r-.42f)/.56f)*Smooth(travel/.18f);
            contact=Smooth((r-.58f)/.399f)*Smooth(travel/.29f);
            Far=ArmPose.Solve(shoulder,wrist,curl,twist,contact,angle);
            if(travel<1)
            {
                // Roll the brim edge-on while passing the chin, then level it above the crown.
                float rotOff=1.61f*(1-Smooth((seated-.55f)/.30f));
                Hat=M.CreateTranslation(-35,35)*M.CreateScale(HatSize)*
                    M.CreateRotation(rot+rotOff)*M.CreateTranslation(Finger);
            }
        }
        else
        {
            if(Prop==HandProp.Umbrella)
            {
                float u=Smooth(open/.57f);
                shoulder+=new V(1.75f*u,-1.23f*u);
                V grip=new(44+side*4.1f,-44-breathing-3.4f*force);
                wrist=V.Lerp(rest,grip,u)+new V(16*Sin(PI*u),-1.4f*Sin(PI*u));
                curl=Smooth(open/.23f);
                angle=-1.62f;contact=Smooth(open/.37f);
            }
            Far=ArmPose.Solve(shoulder,wrist,curl,twist,contact,angle);
        }
        UmbrellaTilt=-.149f-.318f*side+.021f*Sin(1.91f*time)+.39f*(1-Canopy);
        float flick=brushFlick.Value;
        V a=new(1-1.38f*pressure.Value+2.15f*sleeve,-81-breathing-1.3f*sleeve);
        V relaxed=new(-1.8f+3.2f*Sin(.82f*time+.38f)*NightCalm+5.52f*force+
            1.4f*tail-.22f*weight.Speed,8+.55f*breathing-2*force);
        V atCollar=new(16+8*flick,-78-breathing-1.2f*flick);
        var raised=V.Lerp(relaxed,atCollar,sleeve);
        raised.X+=23.1f*Sin(PI*sleeve)-23.8f*strap.Value;
        // Keep the index finger on the shoulder for the sweep, without moving the elbow post-solve.
        Near=ArmPose.Solve(a,raised,.27f*sleeve,-.075f,sleeve,2.58f+.39f*flick);
        if(brushing && !contactMade && sleeve>.948f && Near.Wrist.Y<-71)
        {
            contactMade=true;
            dustAge=snowAge=0;BrushCount++;
            DustOrigin=Near.Wrist+V.TransformNormal(new V(0,13),M.CreateRotation(Near.HandAngle));
        }
    }
}

