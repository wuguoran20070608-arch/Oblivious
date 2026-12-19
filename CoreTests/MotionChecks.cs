using Oblivious.Core;
using System.Numerics;
using static System.MathF;
using V=System.Numerics.Vector2;

internal static class MotionChecks
{
    private sealed class Shot(int hz)
    {
        public readonly WindField Wind=new();
        public readonly TravelerMotion Pose=new();
        public float MaxSpeed,MaxNear,MaxJump,MaxStretch,MaxSlip,MaxHold,MaxBoth;
        public int Flips,Frames;
        public string Worst="";
        public void Reset() => MaxSpeed=MaxNear=MaxJump=MaxStretch=MaxSlip=MaxHold=MaxBoth=0;
        public void Play(SceneWeather scene,double seconds)
        {
            var target=Outfit.Choose(scene);
            Wind.Update(scene);
            if(Frames==0)Pose.Snap(scene,target,Wind,false);
            for(int k=0;k<(int)Math.Round(seconds*hz);k++)
            {
                V before=Pose.FarWrist,near=Pose.NearWrist;
                var scarf=Pose.TailInFront;
                float lastGrip=Pose.Grip;
                Wind.Advance(1d/hz);
                Pose.Update(scene,target,Wind,1d/hz);
                float jump=V.Distance(before,Pose.FarWrist);
                if(MaxJump<jump)Worst=$"{scene.Key} {scene.Speed:N0} km/h at {Wind.Time:F3}s, {Pose.Gesture} {Pose.Prop}, grip {lastGrip:F2}->{Pose.Grip:F2} hat {Pose.HatSeat:F3}";
                MaxJump=Max(MaxJump,jump);
                MaxSpeed=Max(MaxSpeed,jump*hz);
                MaxNear=Max(MaxNear,V.Distance(near,Pose.NearWrist)*hz);
                void Bounds(ArmPose arm)
                {
                    var upper=V.Distance(arm.Shoulder,arm.Elbow);
                    var lower=V.Distance(arm.Elbow,arm.Wrist);
                    MaxStretch=Max(MaxStretch,Max(Abs(upper-49),Abs(lower-44)));
                }
                Bounds(Pose.Far); Bounds(Pose.Near);
                if(Pose.Grip>=.9999f && Pose.HatSeat>=1) MaxSlip=Max(MaxSlip,V.Distance(Pose.Finger,Pose.Brim));
                if(Pose.Grip>=.9f) MaxHold+=1f/hz;
                if(Pose.Grip>.12f && Pose.NearLift>.12f)MaxBoth+=1f/hz;
                if(scarf!=Pose.TailInFront)Flips++;
                Frames++;
            }
        }
    }
    public static void Run(Action<bool,string> test)
    {
        // Interrupt every transition, reconstruct the actual source-over coefficients and
        // check that the foreground alpha never sends through a black frame.
        var blend=new SceneBlend();
        var random=new Random(844);
        blend.Set(SceneWeather.Demo("day"),true);
        float error=0,velocity=0,total=0;
        for(int i=0;i<1500;i++)
        {
            double step=.008+random.NextDouble()*.31;
            var current=Enumerable.Range(0,blend.Count).Select(blend.Weight).ToArray();
            blend.Set(SceneWeather.Demo(SceneWeather.Menu[random.Next(10)].Key),true);
            for(int j=0;j<blend.Count;j++)velocity=Max(velocity,Abs(current[j]-blend.Weight(j)));
            blend.Advance(step);
            float alpha=1;
            for(int j=blend.Count-1;j>=0;j--)
            {
                float weight=blend.Opacity(j)*alpha;
                alpha-=weight;
                error=Max(error,Abs(weight-blend.Weight(j)));
            }
            total=Max(total,Abs(alpha));
        }
        test(velocity<.00001f && total<.00001f && error<.00001f,"1500 interrupted layers");
        blend.Set(SceneWeather.Demo("night"),false);
        test(!blend.InFlight && blend.Weight(blend.Target)==1 && blend.Key=="night","still mode immediate");
        blend.Set(SceneWeather.Demo("rain"),true);blend.Advance(.13);
        test(blend.InFlight && blend.Weight(blend.Target) is >0 and <1,"weather blend in progress");
        blend.Advance(.27);
        test(!blend.InFlight && blend.Key=="rain" && blend.Opacity(blend.Target)==1,"weather transition complete");
        float last=-1; bool ascending=true;
        for(int i=0;i<=1024;i++)
        {
            float next=WindowsMotion.PointToPoint(i/1024f);
            ascending&=next>=last;
            last=next;
        }
        test(ascending && WindowsMotion.PointToPoint(0)==0 && WindowsMotion.PointToPoint(1)==1,"camera easing continuous");
        static SceneWeather Day(int speed)=>SceneWeather.Demo("day",30,speed,90);
        static SceneWeather Rain(int speed)=>SceneWeather.Demo("rain",14,speed,90);
        foreach(int fps in new[]{16,30,60,120})
        {
            var quiet=new Shot(fps);
            quiet.Play(Day(0),60);
            test(quiet.MaxHold==0 && quiet.Pose.TouchCount==0,"no calendar hat gestures");
            quiet.Play(Day(34),1.8);
            test(quiet.Pose.Grip>.995f && quiet.Pose.TouchCount==1,"respond to strong gust");
            int swaps=quiet.Pose.PropChanges;
            float most=0;
            for(int i=0;i<4;i++)
            {
                quiet.Reset();
                quiet.Play(Day(39),.26);
                quiet.Play(Day(38),.18);
                most=Max(quiet.MaxJump,most);
            }
            test(quiet.Pose.Prop==HandProp.SunHat && quiet.Pose.PropChanges==swaps,"debounce brim threshold");
            test(most<4,"contact continuity near 39 km/h");
            quiet.Play(Day(39),3);
            test(quiet.Pose.Prop==HandProp.None && quiet.Pose.PropChanges==swaps+1,"hat safely stowed once");
            quiet.Play(Day(38),4);
            test(quiet.Pose.Prop==HandProp.SunHat && quiet.Pose.HatSeat==1,"hat reinstated");
            quiet.Play(Day(5),4);
            test(quiet.Pose.Grip<.001f,"release after wind subsides");
            var wet=new Shot(fps);
            wet.Play(Rain(29),1.5);
            for(int i=0;i<5;i++){wet.Play(Rain(30),.37);wet.Play(Rain(29),.31);}
            test(wet.Pose.Canopy==1 && wet.Pose.PropChanges==0 && !wet.Pose.Wearing.Hood,"umbrella not toggled by jitter");
            wet.Play(Rain(30),3);
            test(wet.Pose.Prop==HandProp.None && wet.Pose.Wearing.Hood && wet.Pose.PropChanges==1,"close umbrella then don hood");
            wet.Play(Rain(28),3);
            test(wet.Pose.Canopy==1 && !wet.Pose.Wearing.Hood,"reopen umbrella");
            wet.Play(SceneWeather.Demo("storm"),3);
            test(wet.Pose.Wearing.Hood && wet.Pose.Prop==HandProp.None,"storm protection");
            var cold=new Shot(fps);
            cold.Play(SceneWeather.Demo("snow",-5,2,270),60);
            test(cold.Flips==0 && cold.Pose.BrushCount is >=3 and <=7,"scarf and actual snow contact");
            test(cold.MaxStretch<.001f,"constant arm lengths when brushing");
            cold.Play(SceneWeather.Demo("snow",-5,48,270),2.5);
            cold.Play(SceneWeather.Demo("snow",-5,48,90),2.5);
            test(cold.Flips==2,"scarf tip changes depth once per strong reversal");
            var strong=new Shot(fps);
            strong.Play(Day(34),60);
            Console.WriteLine(FormattableString.Invariant($"MOTION {fps} Hz | static wind hold 0 s | 34 km/h hold {strong.MaxHold:F2} s | {strong.Pose.TouchCount} gestures | 39 boundary {most:F3} | near/far speeds {cold.MaxNear:F1}/{quiet.MaxSpeed:F1} | shoulder sweep {cold.Pose.BrushCount} | contact error {strong.MaxSlip:F4} | conflicts {strong.MaxBoth:F2}"));
            test(strong.MaxHold is >1 and <23,"interaction frequency");
            test(strong.MaxBoth<.1,"no competing gestures");
            test(strong.MaxSlip<.10f,"fingertip stays on moving hat");
            test(quiet.MaxStretch<.001f && wet.MaxStretch<.001f && strong.MaxStretch<.001f,"two-link IK");
            test(wet.MaxSpeed<480 && quiet.MaxSpeed<760 && cold.MaxNear<460,"no implausible arm velocity "+quiet.Worst);
            var stress=new Shot(fps);
            var rng=new Random(4402);
            for(int i=0;i<400;i++)
            {
                var key=SceneWeather.Menu[rng.Next(10)].Key;
                stress.Play(SceneWeather.Demo(key,rng.Next(-15,40),rng.Next(75),rng.Next(361)),rng.Next(2,25)*.05);
            }
            Console.WriteLine($"Stress {fps} Hz {stress.Frames} frames | peak far {stress.MaxSpeed:F2} near {stress.MaxNear:F2} | {stress.Worst}");
            test(stress.MaxSpeed<790 && stress.MaxNear<510,"no snapping during rapid changes "+stress.Worst);
            test(stress.MaxStretch<.001f && stress.MaxSlip<.1f,"reach and contact under stress");
            foreach(var (key,_) in SceneWeather.Menu)
            {
                var scene=SceneWeather.Demo(key); stress.Play(scene,5);
                test(stress.Pose.Wearing==Outfit.Choose(scene),"settles "+key);
                stress.Pose.Update(scene,Outfit.Choose(scene),stress.Wind,0,true);
                test(stress.Pose.Wearing==Outfit.Choose(scene) && stress.Pose.Grip==0 && stress.Pose.Blink==0,"static "+key);
            }
        }
    }
}
