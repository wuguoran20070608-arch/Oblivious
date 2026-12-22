namespace Oblivious.Core;

/// <summary>A single mapping for columns, irregularly spaced civil labels and solar events.</summary>
public readonly record struct ForecastAxis(double Left, double Width, int Count, int Stride)
{
    // Leave some room for the first label. A two-hour label is centred in its group,
    // yet every hour (including the last one) still has a full hit target.
    public double Lead => Math.Min(Count-1,Stride-1)*.5;
    public double Step => Width / (Count + Lead);
    public double Center(double index) => Left + (Lead + .5 + index) * Step;
    public double Edge(int index) => index <= 0 ? Left : Left + Math.Min(Width, (Lead + index)*Step);
    public int Nearest(double x) => Math.Clamp((int)Math.Floor((x-Left)/Step-Lead),0,Count-1);
    public IEnumerable<int> Labels()
    {
        for (int i=0;i<Count;i+=Stride)
        {
            // Do not let a lone 25th hour touch the far border on an autumn DST day.
            if (i > 0 && i == Count - 1 && Stride > 1) yield break;
            yield return i;
        }
    }

    public static ForecastAxis Create(double left, double width, int count, double textScale, bool quarters)
    {
        int[] choices = quarters ? [1,2,4,8,16] : [2,3,4,6,8,12,24];
        int stride = choices.FirstOrDefault(s => width*s / (count + (s-1)*.5) >= (quarters ? 54 : 60)*Math.Min(textScale,1.3), choices[^1]);
        if (!quarters && count >= 20 && stride == 3 && width/textScale < 690) stride = 4;
        if (count>=16) stride=Math.Min(stride,quarters?4:8);
        return new(left, width, count, stride);
    }
}

public readonly record struct ForecastScale(double Min, double Step, int Divisions = 4)
{
    public double Max => Min + Step*Divisions;
    public double Project(double value, double top, double bottom) =>
        bottom - (bottom - top) * Math.Clamp((value-Min)/(Max-Min),0,1);

    public static ForecastScale For(ForecastMetric metric, IEnumerable<double> values, bool fahrenheit=false)
    {
        var numbers = values.Where(double.IsFinite).ToArray();
        var low = numbers.DefaultIfEmpty(metric == ForecastMetric.Pressure ? 1013 : 0).Min();
        var high = numbers.DefaultIfEmpty(low).Max();
        if (metric is ForecastMetric.Humidity or ForecastMetric.Clouds) return new(0,25);
        if (metric == ForecastMetric.Ultraviolet) return new(0,Math.Max(3,Math.Ceiling(high/4)));
        if (metric is ForecastMetric.Wind or ForecastMetric.Precipitation or ForecastMetric.Visibility)
        {
            double min = metric == ForecastMetric.Precipitation ? .25 : metric == ForecastMetric.Visibility ? 1 : 2;
            return new(0,Nice(Math.Max(min,high*1.08/4)));
        }
        bool pressure = metric == ForecastMetric.Pressure;
        double baseStep = pressure ? 1 : fahrenheit ? 15 : 10;
        double step = Math.Max(baseStep,Nice((high-low)/3));
        double mid = (pressure ? Math.Round((low + high) / step) : Math.Ceiling((low + high) / step))*step/2;
        if (pressure) mid = Math.Round(mid);
        return new(Math.Min(low,Math.Max(high-4*step,mid-2*step)),step);
    }

    private static double Nice(double raw)
    {
        double unit = Math.Pow(10,Math.Floor(Math.Log10(raw)));
        double n = raw/unit;
        return unit*(n switch { <= 1 => 1, <= 1.5 => 1.5, <= 2 => 2, <= 2.5 => 2.5, <= 3 => 3, <= 4 => 4, <= 5 => 5, <= 6 => 6, <= 8 => 8, _ => 10 });
    }
}
