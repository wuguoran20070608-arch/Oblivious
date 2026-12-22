using System.Numerics;

namespace Oblivious.Core;

public enum MotionQuality { Standard, Light, Still }
public enum Clothing { Parka, Jacket, Windbreaker, Shirt, Summer }
public readonly record struct Outfit(Clothing Layer, bool HasUmbrella, bool Hood, bool SunHat, bool SnowBoots)
{
    public bool Scarf => Layer == Clothing.Parka;
    public bool Gloves => Layer == Clothing.Parka || SnowBoots;
    public string BaseName => Layer switch
    {
        Clothing.Parka => "保暖羽绒服与围巾",
        Clothing.Jacket => "厚夹克与针织衫",
        Clothing.Windbreaker => "防风外套与长裤",
        Clothing.Shirt => "轻薄长袖与休闲裤",
        _ => "短袖与短裤"
    };

    public string Accessory => Hood ? "带帽防水外层与防水鞋" : HasUmbrella ? "雨伞与防水鞋" :
        SnowBoots ? "针织帽、手套与雪地靴" : SunHat ? "宽檐遮阳帽" : Scarf ? "毛线帽与手套" : "轻便徒步鞋";

    public static Outfit Choose(SceneWeather s, Clothing? last = null)
    {
        double t = double.IsFinite(s.Feels) ? s.Feels : s.Temperature;
        ReadOnlySpan<int> bounds = [0,10,18,26];
        int n=0;
        while (n<4 && t >= bounds[n]) n++;
        if (last is {} previous && Math.Abs((int)previous - n)==1 &&
            Math.Abs(t-bounds[Math.Min((int)previous,n)]) < 1.0) n=(int)previous;
        // Snow always adds insulating layers, even when testing deliberately unlikely combinations.
        if (s.Snow) n=Math.Min(1,n);
        bool hood = s.Rain && (s.Speed>=30 || s.Key=="storm");
        return new((Clothing)n, s.Rain && !hood, hood,
            s.IsDay && s.Key is "day" or "cloud" && s.Uv>=4 && n>=3 && s.Speed<39, s.Snow);
    }
}

public readonly record struct SceneWeather(string Key, bool IsDay, double Temperature, double Feels,
    double Speed, int Direction, double VisibilityKm, double Uv, double Precipitation, bool Morning=false)
{
    internal PlaceEntry? Landscape { get; init; }
    internal SurfaceData? Surface { get; init; }
    internal DateTime WallTime { get; init; }
    internal LightQuality Illumination { get; init; }
    internal bool OpaqueCloud { get; init; }
    public static readonly (string Key,string Name)[] Menu =
    [
        ("day","晴天"),("cloud","多云"),("overcast","阴天"),("fog","雾天"),("rain","雨天"),
        ("storm","雷雨"),("snow","雪天"),("dusk","朝霞与晚霞"),("cloudnight","多云夜晚"),("night","晴夜")
    ];
    public bool Rain => Key is "rain" or "storm";
    public bool Snow => Key=="snow";
    public bool Night => !IsDay && Key!="dusk";
    public bool Flora => IsDay && Temperature>=12 && !Snow && Key is "day" or "cloud" or "dusk" or "overcast";
    public bool Birds => (IsDay || Key=="dusk") && Key is "day" or "dusk" or "cloud" or "overcast"
        && Speed<36 && VisibilityKm>2;
    public bool Butterflies => Flora && Speed<23 && Key is "day" or "cloud";
    public float RainAmount => Rain ? Math.Clamp((float)Math.Sqrt(Math.Max(0,Precipitation)*1.5)+(Key=="storm"?.45f:.24f),.24f,1.35f) : 0;
    public string Name { get { foreach (var item in Menu) if (item.Key==Key) return item.Name; return "天气"; } }
    public string WindText => !double.IsFinite(Speed) ? "暂无风速" : Speed<.5 ? "静风" :
        $"{(Direction<0?"风速":WeatherService.Direction(Direction))}  {Speed:0.#} km/h";
    public static SceneWeather Live(Weather w)
    {
        var first=w.Days[0];
        bool dawn=first.Sunrise is {} a && (w.Time-a).TotalMinutes is > -30 and < 42;
        bool evening=first.Sunset is {} b && (w.Time-b).TotalMinutes is > -52 and < 30;
        string key = w.Code switch
        {
            >=71 and <=77 or 85 or 86 => "snow",
            >=95 => "storm",
            >=51 => "rain",
            45 or 48 => "fog",
            3 => w.IsDay ? "overcast" : "cloudnight",
            _ when dawn || evening => "dusk",
            2 => w.IsDay ? "cloud" : "cloudnight",
            _ => w.IsDay ? "day" : "night"
        };
        return new(key,w.IsDay,w.Temperature,w.FeelsLike,w.WindSpeed,w.WindDirection,
            double.IsFinite(w.VisibilityKm)?w.VisibilityKm:14, double.IsFinite(w.Uv)?w.Uv:0,
            double.IsFinite(w.Precipitation)?w.Precipitation:0, dawn) { WallTime=w.Time, OpaqueCloud=w.Code==3 };
    }

    // For the explicit, local demo only. These readings never enter the forecast model or disk.
    public static SceneWeather Demo(string key, double? feels=null, double? speed=null, int direction=95)
    {
        var (temperature,wind,uv,mm,km) = key switch
        {
            "rain" => (14,18,1,.42,5),
            "storm" => (16,48,0,2.5,2),
            "snow" => (-6,11,1,.1,2),
            "fog" => (8,7,0,0d,.6),
            "overcast" => (16,23,2,0d,9),
            "cloud" => (21,16,3,0d,16),
            "night" => (-5,12,0,0d,22),
            "cloudnight" => (7,24,0,0d,12),
            "dusk" => (13,13,0,0d,18),
            _ => (28,14,7,0d,26)
        };
        double chosen=feels??temperature;
        return new(key,key is not ("night" or "cloudnight"), chosen,chosen,speed??wind,direction,km,uv,mm);
    }
}

/// <summary>Camera relative wind (north for the classic scene). X is right, Y is towards the viewer. Input is the wind's source.</summary>
public sealed class WindField
{
    public Vector2 Wind {get; private set;}
    public Vector2 Target {get; private set;}
    public float Power {get; private set;}
    public float Side {get; private set;}
    public float Depth {get; private set;}
    public double Drift {get; private set;}
    public double Near {get; private set;}
    public double Time {get; private set;}
    private bool _initialized;

    public static Vector2 Velocity(double speedKmh, int fromDegrees)
    {
        if (speedKmh < .5 || !double.IsFinite(speedKmh) || fromDegrees is <0 or >360) return Vector2.Zero;
        double angle=fromDegrees*Math.PI/180;
        return new Vector2(-(float)Math.Sin(angle),(float)Math.Cos(angle)) * ((float)speedKmh/3.6f);
    }

    public void Update(SceneWeather conditions, bool snap=false)
    {
        int direction=conditions.Direction;
        if(conditions.Landscape?.Plan is { Bearing: >=0 } plan && direction is >=0 and <=360)
            direction=(direction-plan.Bearing+360)%360;
        Target=Velocity(conditions.Speed,direction);
        if (!_initialized || snap) { Wind=Target; _initialized=true; }
        Advance(0);
    }
    // Analytic variation, deliberately independent from measured wind readings.
    public float Gust(float lag=0)
    {
        float t=(float)Time-lag;
        return 1+.125f*MathF.Sin(t*1.25f)+.1f*MathF.Sin(t*2.31f+.6f)+.18f*MathF.Sin(t*.54f-1);
    }
    public void Advance(double dt)
    {
        if (dt<0 || !double.IsFinite(dt)) return;
        Time+=dt;
        Wind=Vector2.Lerp(Wind,Target,(float)(1-Math.Exp(-dt*2.2)));
        float speed=Wind.Length();
        float power=1-MathF.Exp(-speed/7.8f);
        float factor=speed<.001f ? 0 : power/speed;
        Power=power;
        Side=Wind.X*factor;
        Depth=Wind.Y*factor;
        Drift+=dt*Side*Gust();
        Near+=dt*Depth*Gust(.19f);
    }
}
