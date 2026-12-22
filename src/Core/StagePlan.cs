using System.Text.Json;
using static System.MathF;

namespace Oblivious.Core;

public enum LightQuality { Standard, Economy, Detail }

// Coordinates in the art file, in percent. Source regions never move with the viewport.
// A contact strip is the part of a floor where an entire pair of shoes can rest.
// Barrier lies behind the traveller. It cannot support the feet or cover the torso.
// Front alone can clip the traveller, e.g. a foreground plant on this side of the path.
internal sealed record StagePlan(string Code, string Stamp, float Focus, float Top, int Bearing,
    string Setting, float[][] Floor, float[][] Water, float[][] Sky, float[][] Contacts,
    float[][] Lamps, float[][]? Front=null, float[][]? Barrier=null, string NightSky="city", float[][]? Crowns=null,
    float[][]? ReflectionAxes=null, float[][]? Fixtures=null, float[][]? Posts=null)
{
    private static readonly Lazy<IReadOnlyDictionary<string,StagePlan>> Plans=new(ReadPlans);
    public static StagePlan? Find(string code)=>Plans.Value.GetValueOrDefault(code);
    public static string FileName=>Path.Combine(PlaceIndex.Folder,"stages.json");
    // A narrow crop may zoom out for a bank that ends before the focal point.
    // Extend the painted sky above the source in the same situations as Fit().
    public bool NeedsTopMargin()=>Top<27 || Contacts.Length>0 && Contacts[0][1]<Focus;

    public bool Valid()
    {
        static bool Points(float[]? p) => p is {Length:>=6 and <=512} && p.Length%2==0 &&
            p.All(v=>v>=0 && v<=100);
        if(Code is not {Length:6} || !Code.All(char.IsAsciiDigit) || Stamp is not {Length:16} ||
           !Stamp.All(char.IsAsciiHexDigit) || Focus is < 26 or > 96 || Top is < 0 or > 65 ||
           Bearing is < -1 or >359 || Setting is not ("forest" or "city" or "historic" or "lake" or "open") ||
           NightSky is not ("city" or "suburb" or "rural") ||
           Floor==null || Water==null || Sky==null || Contacts==null || Lamps==null ||
           !Floor.All(Points) || !Water.All(Points) || !Sky.All(Points) || !(Front??[]).All(Points) || !(Barrier??[]).All(Points) ||
           !(Fixtures??[]).All(Points) ||
           Contacts.Length>8 || Lamps.Length>140) return false;
        // Visible shafts of existing lamp posts. Centre, cap, base, diameter per mille of height.
        if(Posts is {Length:>64} || (Posts??[]).Any(p=>p is not {Length:4} ||
            !(p[0]>=0 && p[0]<=100 && p[1]>=0 && p[1]<p[2] && p[2]<=100 && p[3]>=1 && p[3]<=10)))return false;
        // Source foliage rectangle, ground depth, projected span and lateral reach.
        if(Crowns is {Length:>5} || (Crowns??[]).Any(c=>c is not {Length:7} || c.Any(x=>x<0 || x>100) ||
            c[2]<=c[0] || c[3]<=c[1] || c[5]<1 || c[6]<1))return false;
        // Path indices, reflected strength, then a polyline along the foot
        // of the structure. Water visible through an arch can be farther away.
        foreach(var axis in ReflectionAxes??[])
        {
            if(axis is not {Length:>=7 and <=67} || axis.Length%2==0 || Water.Length==0 ||
                axis[0]!=(int)axis[0] || axis[1]!=(int)axis[1] || axis[0]<0 || axis[0]>axis[1] || axis[1]>=Lamps.Length ||
                axis[2] is <1 or >120 || axis.Skip(3).Any(f=>f<0 || f>100))return false;
            for(int x=5;x<axis.Length;x+=2)if(axis[x]<=axis[x-2])return false;
        }
        foreach(var s in Contacts)
        {
            if(s is not {Length:4} || s[0]<0 || s[0]>=s[1] || s[1]>100 ||
                s[2]<40 || s[2]>=100 || s[3] is < 5 or > 58) return false;
            for(int i=0;i<=24;i++)
            {
                float x=float.Lerp(s[0],s[1],i/24f);
                if(!Inside(Floor,x,s[2]) || Inside(Water,x,s[2]) ||
                    Inside(Barrier??[],x,s[2]) || Inside(Front??[],x,s[2]))return false;
            }
        }
        foreach(var l in Lamps)
        {
            // Style, thickness (per mille of height), intensity (%), pairs of path vertices.
            if(l==null || l.Length<7 || l.Length%2!=1 || l.Length>241 || l[0] is <0 or >19 || l[0]!=(int)l[0] ||
               l[0] is 13 or 16 or 17 or 19 && l.Length<9 ||
               l[1] is <.2f or >140 || l[2] is <1 or >150 || !l.Skip(3).All(v=>v>=0 && v<=100))return false;
        }
        return true;
    }

    private static Dictionary<string,StagePlan> ReadPlans()
    {
        var plans=new Dictionary<string,StagePlan>();
        try
        {
            if(new FileInfo(FileName).Length>4_000_000)return plans;
            using var file=File.OpenRead(FileName);
            using var data=JsonDocument.Parse(file,new JsonDocumentOptions{MaxDepth=12});
            foreach(var element in data.RootElement.EnumerateArray())
            {
                try
                {
                    if(element.Deserialize<StagePlan>() is {} item && item.Valid())plans.TryAdd(item.Code,item);
                }
                catch(JsonException) { /* isolate a damaged entry */ }
            }
        }
        catch(Exception ex) when (ex is IOException or InvalidOperationException or JsonException or UnauthorizedAccessException) { }
        return plans;
    }

    public static bool Inside(float[][] shapes,float u,float v)
    {
        foreach(var path in shapes)
        {
            bool inside=false;
            float ax=path[^2],ay=path[^1];
            for(int i=0;i<path.Length;i+=2)
            {
                float bx=path[i],by=path[i+1];
                if((ay>v)!=(by>v) && u<ax+(v-ay)*(bx-ax)/(by-ay))inside=!inside;
                ax=bx;ay=by;
            }
            if(inside)return true;
        }
        return false;
    }
}

// Preserve the perspective of the landmark, even in a short banner. Under the readings
// only, allow the dark, quiet left margin to extend instead of chopping off the feet.
internal readonly record struct ArtFrame(float Left,float Top,float Width,float Height)
{
    private static float Clamp(float x,float min,float max)=>Math.Clamp(x,min,max);
    // Only the soft, detail-free colour at the very edge is allowed to extend.
    // The rest of the painting, including all standing strips, stays at 1:1.
    public const float Seam=.068f;
    public float Split=>Left+Width*Seam;
    public float X(float u)=>Left>0 && u<Seam ? u*Split/Seam : Left+u*Width;
    public float Y(float v)=>Top+Height*v;
    public float U(float x)=>Left>0 && x<Split ? x*Seam/Split : (x-Left)/Width;
    public float V(float y)=>(y-Top)/Height;

    public static ArtFrame Fit(float w,float h,PlaceEntry? area)
    {
        float span=Max(w,3*h);
        if(area?.Plan is not {} plan)
            return new((float)(area?.Left(w,span)??((w-span)/2)),(h-span/3)*.5f,span,span/3);
        // The first registered strip is the primary landing for the *entire*
        // camera move. Picking whichever strip is nearest at each frame made
        // the traveller jump between banks half way through the expansion.
        var primary=plan.Contacts.Length==0 ? null:plan.Contacts[0];
        float target=primary==null ? .915f : Min(.999f,primary[2]*.01f+.057f);
        float top=plan.Top*.01f;
        float protect=Min(58,h*.248f);
        float sh=Max(h*.782f,Min(span/3,Min(h/.745f,(h-protect)/Max(.1f,target-top))));
        // At narrow widths, the bank can be far to the left of the landmark.
        // Widen the view gradually before panning. Keep the original aspect
        // of the building and reserve a corridor beside the weather readings.
        float bank=primary==null ? 1 : primary[1]*.01f;
        float room=Min(w*.635f,Max(w*.53f,Min(315,w*.67f)));
        float reach=plan.Focus*.01f-bank;
        if(reach>0)
            sh=Min(sh,Max(h*.782f,(w*.881f-Min(room,w*.56f))/(3*reach)));
        span=sh*3;
        // A single continuous constraint, including the frame in which sh == h.
        float y=Clamp(Max(Min(0,h-target*sh),protect-sh*top),h-sh,Max(h-sh,Min(sh*.312f,h-target*sh)));
        float narrow=Clamp((800-w)/350,0,1);
        if(primary!=null && primary[0]>=plan.Focus-6)narrow=0;
        float x=span<w ? w-span : Clamp(w*(.72f+.052f*narrow)-plan.Focus*.01f*span,w-span,0);
        // When a real landing ends on the left (e.g. Lugou Bridge), keep it
        // in shot during the whole expansion. Move the crop with the view,
        // extending only the quiet area behind the readings if necessary.
        if(plan.Contacts.Length!=0)
        {
            float wanted=room-bank*span;
            float limit=w*.921f-plan.Focus*.01f*span;
            x=Max(x,Min(wanted,limit));
        }
        return new(x,y,span,sh);
    }

    public (float X,float Y,float Size) Stand(StagePlan plan,float w,float h,float readings,float tools)
    {
        float compact=Clamp((860-w)/390,0,1);
        float goal=Max((.518f+.086f*compact)*w,readings+Min(w*.143f,60));
        foreach(var strip in plan.Contacts)
        {
            float y=Y(strip[2]*.01f);
            if(y>h-3 || y<tools+36)continue;
            float a=X(strip[0]*.01f), b=X(strip[1]*.01f);
            float size=Min(Min(Height*strip[3]*.01f,h*.42f),Min(225,Min(w*.211f,(y-tools-9)*.765f)));
            // Keep both soles within [a,b] including the toe. Leave room for the umbrella.
            size=Min(size,Min((b-a)/.326f,Min((b-readings-5)/.57f,(w-a-4)/.76f)));
            if(size<36)continue;
            float lo=Max(a+size*.148f,readings+Max(26,size*.382f));
            float hi=Min(b-size*.17f,w-size*.61f);
            if(hi<lo)continue;
            return (Clamp(goal,lo,hi),y,size);
        }
        return (goal,h*.90f,0);
    }
}

internal readonly record struct SunLight(float Side,float Elevation,float Warm,float Direct,float Forward)
{
    public static SunLight For(SceneWeather w)
    {
        var p=w.Landscape;
        float side=w.Morning ? .7f : -.7f;
        float height=w.Key=="dusk"?.078f:.68f;
        float forward=Sqrt(Max(0,1-height*height-side*side));
        if(p!=null && w.WallTime!=default)
        {
            // The 12 Chinese cities all use UTC+8. Use the public district centre, not a GPS fix.
            var time=w.WallTime;
            float g=2*PI*(time.DayOfYear-1+((float)time.TimeOfDay.TotalHours-12)/24)/365.2422f;
            float decl=.006918f-.399912f*Cos(g)+.070257f*Sin(g)-.006758f*Cos(2*g)
                +.000907f*Sin(2*g)-.002697f*Cos(3*g)+.00148f*Sin(3*g);
            float eq=229.18f*(.000075f+.001868f*Cos(g)-.032077f*Sin(g)-.014615f*Cos(2*g)-.040849f*Sin(2*g));
            float lat=(float)p.City.Latitude*PI/180;
            float ha=((float)time.TimeOfDay.TotalMinutes+eq+4*((float)p.City.Longitude-120)-720)*PI/720;
            float facing=Max(0,p.Plan?.Bearing??0)*PI/180;
            height=Sin(lat)*Sin(decl)+Cos(lat)*Cos(decl)*Cos(ha);
            float east=-Cos(decl)*Sin(ha),north=Cos(lat)*Sin(decl)-Sin(lat)*Cos(decl)*Cos(ha);
            side=east*Cos(facing)-north*Sin(facing);
            forward=east*Sin(facing)+north*Cos(facing);
        }
        if(p?.Plan?.Bearing==-1)side=forward=0;
        float warmth=Clamp((.48f-height)*2.5f,0,1);
        float strength=w.Key switch { "day"=>1f,"cloud"=>.43f,"dusk"=>.64f,_=>0f };
        if(p?.Plan?.Bearing==-1)strength*=.3f;
        return new(side,height,warmth,strength*Clamp((height+.042f)*8,0,1),forward);
    }
    private static float Clamp(float x,float min,float max)=>Math.Clamp(x,min,max);
}
