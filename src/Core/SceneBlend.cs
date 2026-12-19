namespace Oblivious.Core;

/// <summary>
/// A single, interruptible clock for the panorama, natural light and emitters.
/// Rebase from the current contribution of every image instead of restarting at black.
/// </summary>
internal sealed class SceneBlend
{
    private readonly float[] weights=new float[SceneWeather.Menu.Length];
    private readonly float[] origin=new float[SceneWeather.Menu.Length];
    private readonly SceneWeather[] conditions=new SceneWeather[SceneWeather.Menu.Length];
    private int current=-1;
    private double age, duration;
    public int Count=>weights.Length;
    public bool InFlight=>age<duration;
    public int Target=>current;
    public float Weight(int i)=>weights[i];
    public SceneWeather At(int i)=>conditions[i];
    public static int Index(string? key)=>Array.FindIndex(SceneWeather.Menu,x=>x.Key==key);
    public string? Key=>current<0?null:conditions[current].Key;
    public void Set(SceneWeather s,bool animate)
    {
        int id=Index(s.Key);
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
                if(conditions[i].Night && conditions[i].Key is not ("night" or "cloudnight" or "storm"))
                    value+=.54*weights[i];
            return value;
        }
    }
}
