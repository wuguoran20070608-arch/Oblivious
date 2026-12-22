namespace Oblivious.Core;
internal sealed record Dot(DateOnly Date,double? Upper,double? Lower,double? AvgUpper,double? AvgLower,bool Future,double? P10,double? P90,string? Direction);
internal sealed record PlotSpec(Dot[] Dots,int Metric,bool Yearly,bool Light,bool Fahrenheit,bool High,bool Low,bool Normal,bool Future,bool Cumulative,DateOnly Today,bool Band,string Unit);
internal sealed record SummaryRow(string Label,double? Max,double? Average,double? Min);
internal sealed record Ranking(string Title,string Period,string Normal,string Tip);
internal sealed record WindowData(DateOnly Begin,DateOnly End,DateOnly StatEnd,Daily[] Rows, bool Yearly,bool OnlyForecast,string Title);
internal sealed class Series
{
    internal readonly DateOnly Today,Last;
    private readonly Dictionary<DateOnly,Daily> lookup;
    private readonly Dictionary<int,Daily[]> climate;
    private readonly Dictionary<int,Daily> typical;
    internal bool HasClimate=>climate.Count==366;
    static int Key(DateOnly d)=>DailyBook.Key(d);
    public static readonly string[] Names=["所有月份","一月","二月","三月","四月","五月","六月","七月","八月","九月","十月","十一月","十二月"];
    public Series(DailyBook book)
    {
        Today=book.Today;Last=book.Last;lookup=book.Rows;
        climate=lookup.Values.Where(d=>d.source==Basis.History && d.date.Year is >=1991 and <=2020 && book.Normals.ContainsKey(Key(d.date)))
            .GroupBy(d=>Key(d.date)).ToDictionary(g=>g.Key,g=>g.ToArray());
        static double? Mean(IEnumerable<double?> source)=>source.Average();
        typical=climate.ToDictionary(p=>p.Key,p=>new Daily(p.Value[0].date,p.Value.Average(v=>v.hi),p.Value.Average(v=>v.lo),
            Mean(p.Value.Select(v=>v.mm)),Mean(p.Value.Select(v=>v.rh)),Mean(p.Value.Select(v=>v.wind)),Mean(p.Value.Select(v=>v.mean))));
    }
    public WindowData Range(int year,int month)
    {
        if(month<0 || month>12 || year!=0 && (year<1991||year>Today.Year+1))throw new ArgumentOutOfRangeException();
        if(month!=0 && year==0)year=Today.Year;
        bool annual=month==0;
        DateOnly begin=year==0?Today.AddYears(-1):new(year,Math.Max(month,1),1);
        DateOnly end=year==0?Last:(annual?begin.AddYears(1):begin.AddMonths(1)).AddDays(-1);
        if(annual && year==Today.Year && end>Last)end=Last;
        bool only=begin>=Today;
        DateOnly through=only?(end>Last?Last:end):end>=Today?Today.AddDays(-1):end;
        var rows=Enumerable.Range(0,Math.Max(0,through.DayNumber-begin.DayNumber+1)).Select(i=>lookup.GetValueOrDefault(begin.AddDays(i))).OfType<Daily>().ToArray();
        var title=year==0?"过去 12 个月":only?rows.Length>0?"预报 "+rows.Length+" 天":"暂无预报":annual?year==Today.Year?"今年至今":year+" 年":month==Today.Month&&year==Today.Year?"本月至今":month+" 月";
        return new(begin,end,through,rows,annual,only,title);
    }
    public static double ConvertTemp(double c,bool f)=>f?32+c*1.8:c;
    public static string Compass(double degrees)=>new[]{"北","东北","东","东南","南","西南","西","西北"}[((int)Math.Floor(((degrees%360)+360+22.5)/45))%8];
    public string Origin(DateOnly d)=>lookup.GetValueOrDefault(d)?.source switch{
        Basis.Forecast=>"预报",Basis.Archive=>"归档预报",Basis.History=>"ERA5",_=>typical.ContainsKey(Key(d))?"常年参照":"缺测"};
    public Dot[] Plot(WindowData range,int metric,int water,bool cumulative,bool fahrenheit){
        int n=range.End.DayNumber-range.Begin.DayNumber+1;
        var result=new Dot[n];
        double? total=0,averageTotal=0;
        double? V(Daily item)=>metric switch {
            0=>ConvertTemp(item.hi,fahrenheit),
            1=>water switch{1=>item.rain,2=>item.snow,_=>item.mm},
            2=>item.rh,_=>item.wind
        };
        for(int i=0;i<n;i++){
            DateOnly date=range.Begin.AddDays(i);
            var v=lookup.GetValueOrDefault(date);
            var normal=climate.GetValueOrDefault(Key(date))??[];
            var nums=normal.Select(d=>V(d)).OfType<double>().Order().ToArray();
            double? upper=v==null?null:V(v), lower=metric==0&&v!=null?ConvertTemp(v.lo,fahrenheit):null;
            double? avg=nums.Length>0?nums.Average():null;
            double? avgLow=metric==0&&normal.Length>0?ConvertTemp(typical[Key(date)].lo,fahrenheit):null;
            double? p10=metric==0?Quantile(normal.Select(d=>ConvertTemp(d.lo,fahrenheit)).Order().ToArray(),.1):Quantile(nums,.1);
            double? p90=Quantile(nums,.9);
            if(metric==1&&cumulative){
                total+=upper;averageTotal+=avg;upper=total;avg=averageTotal;p10=p90=null;
            }
            string? dir=metric==3&&v!=null&&v.dir is double angle?Compass(angle):null;
            result[i]=new(date,upper,lower,avg,avgLow,date>=Today,p10,p90,dir);
        }
        return result;
    }
    static double? Quantile(double[] a,double q){
        if(a.Length==0)return null;
        double at=(a.Length-1)*q;int j=(int)at;
        return a[j]+(a[Math.Min(j+1,a.Length-1)]-a[j])*(at-j);
    }
    public static SummaryRow[] Summary(WindowData window,bool fahrenheit){
        SummaryRow Make(string name,Func<Daily,double?> select){
            var values=window.Rows.Select(select).OfType<double>().ToArray();
            return values.Length==0?new(name,null,null,null):new(name,values.Max(),values.Average(),values.Min());
        }
        string unit=fahrenheit?"°F":"°C";
        return [Make("高温 ("+unit+")",v=>ConvertTemp(v.hi,fahrenheit)),Make("低温 ("+unit+")",v=>ConvertTemp(v.lo,fahrenheit)),
            Make("降水 (毫米)",v=>v.mm),Make("风速 (公里/小时)",v=>v.wind)];
    }
    public Ranking[] Info(WindowData window,bool fahrenheit){
        // Compare equal local calendar dates. December can straddle the rolling-year boundary.
        var dates=window.Rows.Select(d=>d.date).ToArray();
        var mask=dates.Where(d=>typical.ContainsKey(Key(d))).Select(d=>typical[Key(d)] with {date=d}).ToArray();
        bool yearly=window.Yearly;
        Ranking Row(string name,Func<Daily,double?> v,bool max,string unit){
            (string title,string detail) Rank(IEnumerable<Daily> data){
                var groups=data.Where(d=>v(d)!=null).GroupBy(d=>yearly?d.date.Month:d.date.Day)
                    .Select(g=>(d:g.First().date,avg:g.Average(v)!.Value)).OrderBy(g=>max?-g.avg:g.avg).ThenBy(g=>g.d).ToArray();
                if(groups.Length==0)return ("—","缺测");
                var (date,avg)=groups[0];
                if(unit.StartsWith("°"))avg=ConvertTemp(avg,fahrenheit);
                return (yearly?Names[date.Month]:$"{date.Month}月{date.Day}日",$"{avg:0.##} {unit}");
            }
            var a=Rank(window.Rows);var b=Rank(mask);
            return new(name,a.title,b.title,$"{name}\n所选时段　{a.title}  {a.detail}\n常年同期　{b.title}  {b.detail}");
        }
        string u=fahrenheit?"°F":"°C";
        return [
            Row(yearly?"最热的月份":"最热的一天",d=>yearly?d.mean:d.hi,true,u),
            Row(yearly?"最冷的月份":"最冷的一天",d=>yearly?d.mean:d.lo,false,u),
            Row(yearly?"湿度最高的月份":"湿度最高的一天",d=>d.rh,true,"%"),
            Row(yearly?"风速最大的月份":"风速最大的一天",d=>d.wind,true,"km/h")
        ];
    }
}
