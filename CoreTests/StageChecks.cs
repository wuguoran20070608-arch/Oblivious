using System.Security.Cryptography;
using System.Text.Json;
using Oblivious.Core;

internal static class StageChecks
{
    internal static void Run(Action<bool,string> check,bool partial)
    {
        var places=PlaceIndex.All;
        using var data=JsonDocument.Parse(File.ReadAllBytes(StagePlan.FileName));
        var codes=data.RootElement.EnumerateArray().Select(j=>j.GetProperty("Code").GetString()!).ToArray();
        check(codes.Distinct().Count()==codes.Length,"duplicate registrations");
        check(codes.All(s=>places.Any(p=>p.Code==s)),"unknown code");
        if(!partial)check(codes.Length==196 && codes.Length==places.Count,"missing plans");
        var ids=new HashSet<string>();
        var hidden=new List<string>();
        int lightPaths=0,hasLake=0,views=0,steps=0;
        float worstMove=0;
        foreach(var code in codes)
        {
            var e=places.Single(p=>p.Code==code);
            var plan=e.Plan ?? throw new InvalidDataException("Scene rejected: "+code);
            check(plan.Valid() && plan.Code==code,"invalid "+code);
            var bytes=File.ReadAllBytes(e.ImageFile);
            check(Convert.ToHexString(SHA256.HashData(bytes).AsSpan(0,8))==plan.Stamp,"stamp "+code);
            check(ids.Add(plan.Stamp),"duplicate art "+code);
            check(bytes is [255,216,..,255,217],"incomplete jpeg "+code);
            check((e with {Uncalibrated=true}).Plan==null,"bad files must detach masks");
            check(Math.Abs(plan.Focus-e.Focus*100)<.001f,"fallback focus "+code);
            check((plan.Water.Length==0)==(e.Horizon==0),"fallback shore "+code);
            foreach(var s in plan.Contacts)
                for(int i=0;i<=96;i++)
                {
                    float x=float.Lerp(s[0],s[1],i/96f);
                    check(StagePlan.Inside(plan.Floor,x,s[2]) && !StagePlan.Inside(plan.Water,x,s[2]) &&
                        !StagePlan.Inside(plan.Front??[],x,s[2]) && !StagePlan.Inside(plan.Barrier??[],x,s[2]),"support "+code);
                }
            if(plan.Water.Length!=0)hasLake++;
            lightPaths+=plan.Lamps.Length;
            // A fixed set of five screenshots can miss a brief change of landing.
            // Check every intervening DIP at a range of text and window widths.
            foreach(var (width,head) in new[]{(472,208),(472,245),(595,220),(645,262),(753,248),
                 (851,265),(912,275),(960,302),(1060,252),(1132,264),(1132,294),(1440,286),(1760,290),(2400,298)})
            {
                int low=Math.Clamp((int)Math.Round(width*.21),222,310);
                int high=Math.Min(570,(int)(width*.42+105));
                var f0=ArtFrame.Fit(width,low,e);
                var prev=f0.Stand(plan,width,low,head,53);
                for(int h=low;h<=high;h++)
                {
                    var f=ArtFrame.Fit(width,h,e);
                    var next=f.Stand(plan,width,h,head,53);
                    float delta=Math.Max(Math.Abs(next.X-prev.X),Math.Max(Math.Abs(next.Y-prev.Y),Math.Abs(next.Size-prev.Size)));
                    worstMove=Math.Max(delta,worstMove);
                    if(delta>4.05f || (next.Size>0)!=(plan.Contacts.Length>0) ||
                        Math.Abs(f.Top-f0.Top)>4.05f || Math.Abs(f.X(plan.Focus*.01f)-f0.X(plan.Focus*.01f))>5.1f)
                        throw new InvalidOperationException($"camera discontinuity {code} {width}x{h} clear {head} motion {delta} {prev} -> {next} y {f0.Top}->{f.Top}");
                    f0=f;prev=next;steps++;
                }
            }
            foreach(var (width,head) in new[]{(384,214),(472,218),(607,270),(815,270),(1132,290),(1650,330),(2400,382)})
            for(int i=0;i<=12;i++)
            {
                float h=float.Lerp(width==1132?235:222,Math.Clamp(width*.42f+52,305,570),i/12f);
                var f=ArtFrame.Fit(width,h,e);
                check(float.IsFinite(f.Left+f.Height+f.Top+f.Width) && f.Width>0 && f.Height>0,"camera "+code);
                check(Math.Abs(f.Width-3*f.Height)<.001f,"perspective "+code);
                check(f.Y(1)>=h-.01f && f.X(1)>=width-.01f,"edge coverage "+code);
                check(f.Top<=.01f || plan.NeedsTopMargin() && f.Top<=f.Height*.32f+.01f,"sky gap "+code);
                for(int j=0;j<=32;j++)
                {
                    float u=j/32f;
                    check(Math.Abs(f.U(f.X(u))-u)<.0001 && Math.Abs(f.V(f.Y(u))-u)<.0001,"projection "+code);
                }
                var stand=f.Stand(plan,width,h,head,52);
                views++;
                if(stand.Size<=0)
                {
                    if(plan.Contacts.Length>0 && i is 0 or 12 && width>=472 && width<=1132)
                        hidden.Add($"{code}/{width}x{h:F0}");
                    continue;
                }
                check(plan.Contacts.Length>0 && stand.X>=head && stand.X<width && stand.Y<h,"placement "+code);
                // A complete strip occluding the head or torso is never acceptable.
                // A railing behind the traveller belongs in Barrier, not in Front.
                if(plan.Front is {Length:>0})
                {
                    for(int j=16;j<=94;j+=2)
                    {
                        float v=100*f.V(stand.Y-stand.Size*j*.01f);
                        float u=100*f.U(stand.X);
                        check(!StagePlan.Inside(plan.Front,u,v),"body hidden by foreground "+code);
                    }
                }
                for(int j=-14;j<=16;j++)
                {
                    float x=100*f.U(stand.X+stand.Size*j*.01f),y=100*f.V(stand.Y);
                    check(StagePlan.Inside(plan.Floor,x,y) && !StagePlan.Inside(plan.Water,x,y) &&
                        !StagePlan.Inside(plan.Front??[],x,y) && !StagePlan.Inside(plan.Barrier??[],x,y),"shoe outside floor "+code);
                }
            }
        }

        var first=StagePlan.Find("420111")!;
        check(first.Valid(),"test sample missing");
        check(!(first with {Stamp="00000"}).Valid(),"bad image code");
        check(!(first with {Sky=[[2,3,5,7,8]]}).Valid(),"damaged contour");
        check(!(first with {Lamps=[[24,3,80,0,0,10,10]]}).Valid(),"unknown fixture");
        check(!(first with {NightSky="unknown"}).Valid(),"unknown night sky");
        check(!(first with {Crowns=[[30,10,20,46,67,12,4]]}).Valid(),"reversed crown");
        check(!(first with {Posts=[[28,30,20,3]]}).Valid(),"reversed lamp post");
        check(!(first with {Fixtures=[[2,8,4,5,45,102]]}).Valid(),"unbounded mount");
        check(!(first with {ReflectionAxes=[[0,first.Lamps.Length,90,10,60,90,65]]}).Valid(),"unknown light reflection");
        check(!(first with {ReflectionAxes=[[0,0,100,29,55,5,60]]}).Valid(),"reversed reflection axis");
        check(!(first with {Contacts=[[60,60,65,32]]}).Valid(),"zero length");
        check(!(first with {Water=first.Floor}).Valid(),"stand on water");
        check(!(first with {Contacts=[[33,55,44,27]]}).Valid(),"stand above ground");
        check(!(first with {Barrier=first.Floor}).Valid(),"rail blocks standing strip");
        if(StagePlan.Find("440308") is {} beach)
            check(beach.Front is not {Length:>0} && beach.Barrier is {Length:>0},"Dameisha railing is behind the person");
        // Measurements against the original plates, independent of the annotated support tests.
        if(StagePlan.Find("440113") is {} garden)
            check(!StagePlan.Inside(garden.Floor,29,95.8f) && garden.Contacts.Length>0 &&
                garden.Contacts.All(c=>c[0]>=37),"Baomo Garden tree pit and raised stone edging");
        if(StagePlan.Find("110118") is {} canal)
            check(!StagePlan.Inside(canal.Floor,48,95.7f) && canal.Contacts.Length>0 &&
                canal.Contacts.All(c=>c[1]<=45.5f || c[1]<=48 && c[2]>=97.7f),"Gubei Water Town towpath kerb clearance");
        var sample=places.Single(p=>p.Code=="420111");
        var dawn=SceneWeather.Demo("day") with {Landscape=sample,WallTime=new DateTime(2026,5,15,8,0,0)};
        var rising=SunLight.For(dawn);
        var setting=SunLight.For(dawn with {WallTime=dawn.WallTime.AddHours(9)});
        check(rising.Side>.1 && setting.Side<-.1,"east to west sun");
        foreach(var sun in new[]{rising,setting})
            check(Math.Abs(sun.Side*sun.Side+sun.Elevation*sun.Elevation+sun.Forward*sun.Forward-1)<.00001,"orthonormal solar projection");
        foreach(var p in places.Where(p=>p.Plan?.Bearing==-1))
        {
            var muted=SunLight.For(dawn with { Landscape=p });
            check(muted.Side==0 && muted.Forward==0 && muted.Direct<=.3f,"unverified orientation "+p.Code);
        }
        check(rising.Direct>0 && setting.Direct>0,"daylight");
        check(SunLight.For(dawn with {WallTime=dawn.WallTime.Date}).Direct==0,"midnight");
        check(SunLight.For(dawn with {Key="overcast"}).Direct==0,"overcast");
        foreach(var key in new[]{"rain","fog","snow","storm","night"})
            check(SunLight.For(dawn with {Key=key}).Direct==0,key+" direct light");
        Console.WriteLine($"Stages {codes.Length}. Views {views}. Lights {lightPaths}. Water {hasLake}.");
        Console.WriteLine(FormattableString.Invariant($"Zoom samples {steps}. Largest change per 1 DIP: {worstMove:F3} DIP."));
        Console.WriteLine($"No fitting site (conservative text clearance): {hidden.Count} {string.Join(" ",hidden.Take(50))}");
        check(hidden.Count==0,"missing landing");
    }
}
