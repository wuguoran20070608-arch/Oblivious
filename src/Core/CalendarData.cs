using System.Globalization;
using System.Text.Json;

namespace Oblivious.Core;

internal sealed record DateCell(DateOnly Date,Basis Kind,double High,double Low,int? Code,double? Mm,double? WetFraction,int Samples)
{
    public bool HasData => Kind!=Basis.Missing;
    public string Source=>Kind switch{
        Basis.History=>"ERA5 再分析",Basis.Archive=>"归档预报",Basis.Forecast=>"逐日预报",Basis.Climate=>"常年同期",_=>"暂无数据"};
    public string Condition=>Code switch{
        null=>Kind==Basis.Climate?"常年平均值":"天气代码缺测",
        0=>"晴朗",1=>"大部晴朗",2=>"局部多云",3=>"阴天",45 or 48=>"雾",
        51 or 53 or 55=>"毛毛雨",56 or 57 or 66 or 67=>"冻雨",61=>"小雨",63=>"中雨",65=>"大雨",
        71 or 73 or 75 or 77=>"降雪",80 or 81 or 82=>"阵雨",85 or 86=>"阵雪",>=95=>"雷暴",_=>"天气状况未知"};
}
internal sealed record Summary(int History,int Archive,int Forecast,int Climate,int Missing,int Dry,int Wet,double? High,double? Low,int TempCount)
{
    public bool Estimated=>Climate>0;
    public static Summary From(IReadOnlyList<DateCell> cells)
    {
        int Count(Basis kind)=>cells.Count(c=>c.Kind==kind);
        var valid=cells.Where(c=>c.HasData).ToArray();
        var precip=valid.Where(c=>c.WetFraction.HasValue).ToArray();
        int wet=(int)Math.Round(precip.Sum(c=>c.WetFraction!.Value),MidpointRounding.AwayFromZero);
        return new(Count(Basis.History),Count(Basis.Archive),Count(Basis.Forecast),Count(Basis.Climate),
            cells.Count-precip.Length,precip.Length-wet,wet,
            valid.Length==0?null:valid.Average(c=>c.High),valid.Length==0?null:valid.Average(c=>c.Low),valid.Length);
    }
}
internal sealed class CalendarData(DailyBook book)
{
    public DateOnly CapturedDay=>book.Today;
    public DateOnly Start=>book.Start;
    public SymbolStat Statistic(DateOnly d)=>book.Normals.GetValueOrDefault(DailyBook.Key(d))?.Symbols??new("",[],0);
    public DateOnly Until=>book.Last;
    public DateCell Get(DateOnly date){
        if(book.Rows.TryGetValue(date,out var v))return new(date,v.source,v.hi,v.lo,v.code,v.mm,v.mm==null?null:v.mm>=.1?1:0,1);
        if(date>Until&&book.Normals.TryGetValue(DailyBook.Key(date),out var n))
            return new(date,Basis.Climate,n.hi,n.lo,null,null,n.wet,n.n);
        return new(date,Basis.Missing,0,0,null,null,null,0);
    }
    public static DateOnly[] DisplayDates(DateOnly first){
        int offset=((int)first.DayOfWeek+6)%7;
        // MSN keeps a final neighbour week when the month ends on Sunday.
        int count=Math.Clamp((offset+DateTime.DaysInMonth(first.Year,first.Month))/7+1,5,6)*7;
        return Enumerable.Range(-offset,count).Select(first.AddDays).ToArray();
    }
    public DateCell[] Month(DateOnly first)=>Enumerable.Range(0,DateTime.DaysInMonth(first.Year,first.Month))
        .Select(i=>Get(first.AddDays(i))).ToArray();
}
