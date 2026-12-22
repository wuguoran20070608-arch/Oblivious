namespace Oblivious.Core;

/// <summary>
/// A single, interruptible clock for the panorama, natural light and emitters.
/// Rebase from the current contribution of every image instead of restarting at black.
/// </summary>
internal sealed class SceneBlend
{
    // Spare slots keep same-weather city changes on the same timeline as wind and light.
    public static int Capacity => SceneWeather.Menu.Length + 3;
    private readonly float[] weights=new float[Capacity];
    private readonly float[] origin=new float[Capacity];
    private readonly SceneWeather[] conditions=new SceneWeather[Capacity];
    private int current=-1;
    private double age, duration;
    public int Count=>weights.Length;
    public bool InFlight=>age<duration;
    public int Target=>current;
    public float Weight(int i)=>weights[i];
    public SceneWeather At(int i)=>conditions[i];
    public static int Index(string? key)=>Array.FindIndex(SceneWeather.Menu,x=>x.Key==key);
    public string? Key=>current<0?null:conditions[current].Key;
    public static bool SameView(SceneWeather a,SceneWeather b) => a.Key == b.Key &&
        a.Landscape?.Code == b.Landscape?.Code && (a.Landscape == null || (a.Night == b.Night && a.Morning == b.Morning &&
        a.OpaqueCloud==b.OpaqueCloud && a.Illumination==b.Illumination &&
        a.WallTime.Ticks/TimeSpan.TicksPerMinute==b.WallTime.Ticks/TimeSpan.TicksPerMinute));

    public int Slot(SceneWeather s)
    {
        int primary=Index(s.Key);
        if(primary<0)return -1;
        if(current>=0 && SameView(conditions[current],s))return current;
        for(int i=0;i<Count;i++)
            if(weights[i]>0 && SameView(conditions[i],s))return i;
        if(weights[primary]<=.0001f && current!=primary)return primary;
        int best=primary;
        for(int i=SceneWeather.Menu.Length;i<Count;i++)
            if(i!=current && (best==current || weights[i]<weights[best]))best=i;
        return best;
    }

    public void Set(SceneWeather s,bool animate)
    {
        int id=Slot(s);
        if(id<0)return;
        conditions[id]=s;
        if(!animate || current<0)
        {
            current=id;
            Complete();
            return;
        }
        if(current==id)return;
        Array.Copy(weights,origin,Count);
        current=id;
        age=0;
        duration=.333;
    }
    public void Complete()
    {
        age=duration;
        Array.Clear(weights);
        // Drop references to old surfaces as soon as the fade is finished.
        for(int i=0;i<Count;i++)
            if(i!=current)conditions[i]=default;
        if(current>=0)weights[current]=1;
    }
    public bool Advance(double seconds)
    {
        if(!InFlight || seconds<=0 || !double.IsFinite(seconds))return false;
        age+=seconds;
        if(!InFlight){Complete();return true;}
        float u=(float)(age/duration);
        float k=u*u*(3-2*u);
        for(int i=0;i<Count;i++)weights[i]=origin[i]*(1-k)+(i==current?k:0);
        return true;
    }
    // Porter-Duff source-over. The first participating photograph stays opaque.
    public float Opacity(int i)
    {
        if(weights[i]<=0)return 0;
        float lower=0;
        for(int j=0;j<=i;j++)lower+=weights[j];
        return weights[i]/lower;
    }
    public double Twilight
    {
        get
        {
            double value=0;
            for(int i=0;i<Count;i++)
                if(conditions[i].Landscape == null && conditions[i].Night && conditions[i].Key is not ("night" or "cloudnight" or "storm"))
                    value+=.54*weights[i];
            return value;
        }
    }
}
