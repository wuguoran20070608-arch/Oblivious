using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;

namespace Oblivious;
public sealed partial class MainWindow
{
    private static readonly string[] TileNames=["温度","体感温度","云量","降水","风速","湿度","紫外线","空气质量指数","能见度","气压","太阳","月相"];
    private static readonly ForecastMetric?[] TileMetrics=[ForecastMetric.Overview,ForecastMetric.Apparent,
        ForecastMetric.Clouds,ForecastMetric.Precipitation,ForecastMetric.Wind,ForecastMetric.Humidity,
        ForecastMetric.Ultraviolet,null,ForecastMetric.Visibility,ForecastMetric.Pressure,null,null];
    private sealed record DetailTile(Button Button,Grid Host,TextBlock Label,TextBlock Grade,TextBlock Note,Canvas Canvas,Image Image,Viewbox Box);
    private readonly List<DetailTile> _tiles=[];
    private Weather? _detailDrawn;
    private int _detailCols;
    private (bool Dark,bool Contrast,bool F,double Scale) _lastTileTheme;
    private (FeedResult<AirReading>? Air,bool Loading,bool Started) _lastAir;

    private static int DetailColumns(double width)=>width switch{>=1180=>4,>=856=>3,>=564=>2,_=>1};
    private static string SpeedLevel(double speed)
    {
        double[] thresholds=[1,6,12,20,29,39,50,62,75,89,103,118];
        string[] descriptions=["静风","软风","轻风","微风","和风","清劲风","强风","疾风","大风","烈风","狂风","暴风","飓风级"];
        var level=thresholds.Count(x=>speed>=x);
        return $"{level} 级{descriptions[level]}";
    }
    private static string LocalStamp(long unix,string zone)
    {
        var t=DateTimeOffset.FromUnixTimeSeconds(unix);
        return TimeZoneInfo.TryFindSystemTimeZoneById(zone,out var z)?
            TimeZoneInfo.ConvertTime(t,z).ToString("M月d日 HH:mm"):t.ToString("M/d HH:mm 'UTC'");
    }

    private DetailTile CreateTile(int id)
    {
        var b=ButtonFor(TileNames[id],double.NaN);
        b.Padding=new Thickness(0);b.CornerRadius=new CornerRadius(14);
        b.VerticalAlignment=VerticalAlignment.Stretch;
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        b.VerticalContentAlignment=VerticalAlignment.Stretch;
        var grid=new Grid{RowSpacing=3,Padding=new Thickness(16,13,16,14)};
        for(int i=0;i<4;i++)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var heading=Text(TileNames[id],15,true);
        At(grid,heading,0);
        var graph=new Canvas{Width=300,Height=142};
        var image=new Image{Width=300,Height=142,Stretch=Stretch.Fill};
        graph.Children.Add(image);
        var diagram=new Viewbox{Child=graph,Height=138,Stretch=Stretch.Uniform,IsHitTestVisible=false};
        At(grid,diagram,0,1);
        var status=Text("",14,true);
        status.TextWrapping=TextWrapping.Wrap;
        var note=Text("",13);
        note.MaxLines=0;note.TextWrapping=TextWrapping.Wrap;note.TextTrimming=TextTrimming.CharacterEllipsis;
        note.VerticalAlignment=VerticalAlignment.Top;
        At(grid,status,0,2);At(grid,note,0,3);
        b.Content=grid;
        b.Click+=(_,_)=>{
            if(TileMetrics[id] is {} metric)JumpToHour(b,_timeline.Today,metric);
            else ShowInstrument(id,b);
        };
        Highlights.Children.Add(b);
        return new(b,grid,heading,status,note,graph,image,diagram);
    }

    private void DrawDetails()
    {
        if(_vm.Report is not {} w || _closed || _timeline==null)return;
        double width=Highlights.ActualWidth;
        if(width<100)return;
        while(_tiles.Count<12)_tiles.Add(CreateTile(_tiles.Count));
        int cols=DetailColumns(width/Math.Min(1.55,1+.48*(TextScale-1)));
        if(_detailCols!=cols){
            _detailCols=cols;
            Columns(Highlights,Enumerable.Repeat(-1d,cols).ToArray());
            Highlights.RowDefinitions.Clear();
            for(int i=0;i<12;i++){
                if(i%cols==0)Highlights.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
                Grid.SetColumn(_tiles[i].Button,i%cols);Grid.SetRow(_tiles[i].Button,i/cols);
            }
        }
        bool showStamp=width/TextScale>=430;
        if(showStamp)DetailStamp.MaxWidth=Math.Max(40,width*.5);
        if(!ReferenceEquals(w,_detailDrawn) || showStamp!=(DetailStamp.Text.Length>0))
            DetailStamp.Text=showStamp?$"{w.City.Name}  ·  {w.Time:HH:mm} {(w.IsCached?"缓存":"当地时间")}":"";
        var theme=(Dark,Contrast,_vm.Prefs.Fahrenheit,TextScale);
        bool repaint=!ReferenceEquals(w,_detailDrawn) || theme!=_lastTileTheme;
        if(!repaint && _lastAir==(_air,_airBusy,_airStarted))return;
        _lastAir=(_air,_airBusy,_airStarted);_lastTileTheme=theme;_detailDrawn=w;
        if(!repaint)
        {
            RefreshCard(7,w,[],[],default);
            return;
        }

        var daySpan=_timeline.Dates[_timeline.Today].Range;
        var today=_timeline.Samples[daySpan.First..daySpan.Limit];
        var next=_timeline.Samples.Skip(_timeline.Current+1).Take(24).ToArray();
        var evening=today.MinBy(h=>Math.Abs(18-h.Time.Hour))!;
        var moon=MoonPhase.At(evening.Instant);
        for(int i=0;i<_tiles.Count;i++)RefreshCard(i,w,today,next,moon);
    }

    private void RefreshCard(int id,Weather w,Hour[] today,Hour[] next,MoonPhase moon)
    {
        var tile=_tiles[id];
        tile.Button.Background=Contrast?NormalBackground:Ink(Dark?0x282F50:0xF4F7FF);
        tile.Button.BorderBrush=Contrast?NormalInk:Ink(Dark?0xBBCBF8:0x23457B,20);
        tile.Button.BorderThickness=new Thickness(1);
        tile.Label.Foreground=tile.Grade.Foreground=Fg;
        tile.Note.Foreground=Quiet;
        tile.Note.MinHeight=38*TextScale;
        tile.Box.Height=136+54*(TextScale-1);
        var graph=tile.Canvas;
        while(graph.Children.Count>1)graph.Children.RemoveAt(graph.Children.Count-1);
        var now=_timeline.Samples[_timeline.Current];
        var day=w.Days[0];
        var air=_air?.Value;
        double rain=id==3 && next.Length==24 && next.All(h=>double.IsFinite(h.Precipitation))
            ?next.Sum(h=>h.Precipitation):double.NaN;
        double value=id switch {
            0=>w.Temperature,1=>w.FeelsLike,2=>now.Cloud,3=>rain,4=>w.WindSpeed,5=>w.Humidity,
            6=>w.Uv,7=>air?.Index??double.NaN,8=>w.VisibilityKm,9=>w.Pressure,10=>w.Time.TimeOfDay.TotalHours,_=>moon.Lit
        };
        double Metric(Hour h)=>id switch{0=>h.Temperature,1=>h.Apparent,2=>h.Cloud,4=>h.WindSpeed,
            5=>h.Humidity,6=>h.Uv,8=>h.VisibilityKm,9=>h.Pressure,_=>double.NaN};
        // Only the line charts and verbal trend summaries read this series.
        double[] trace=id is 0 or 1 or 5 or 9?Enumerable.Range(-5,7).Select(n=>{
            var idx=_timeline.Current+n;
            if(n==0)return value;
            return idx>=0 && idx<_timeline.Samples.Length?Metric(_timeline.Samples[idx]):double.NaN;
        }).ToArray():[];
        string trend(string label,double epsilon=.45)=>
            !double.IsFinite(trace[2])?label:label+(value-trace[2]>epsilon?"上升":trace[2]-value>epsilon?"下降":"平稳");
        string Later(string unit,string fmt="0.#")=>next.Length<3||!double.IsFinite(Metric(next[2]))?"":
            $"预计 {next[2].Time:HH:mm} 为 "+(unit=="°"?Degrees(Metric(next[2])):Formatted(Metric(next[2]),unit,fmt))+"。";
        string detail="";
        void T(string s,double x,double y,double size,bool bold=false,bool dim=false,double width=0,TextAlignment align=TextAlignment.Left)
        {
            var t=new TextBlock{Text=s,FontSize=size,Foreground=dim?Quiet:Fg,TextAlignment=align,
                IsTextScaleFactorEnabled=false,FontWeight=bold?Microsoft.UI.Text.FontWeights.SemiBold:Microsoft.UI.Text.FontWeights.Normal};
            if(width>0)t.Width=width;
            Plot(graph,t,x,y);
        }
        void Mid(string s,double y,double size=15,bool bold=false)=>T(s,0,y,size,bold,false,300,TextAlignment.Center);
        void Note(string summary,string explanation,string reading)
        {
            tile.Grade.Text=summary;
            tile.Note.Text=explanation;
            detail=string.Join("，",new[]{TileNames[id],reading,summary,explanation}.Where(t=>t.Length>0));
        }
        if(!double.IsFinite(value)){
            Mid(id==7&&_airBusy?"正在更新…":"—",46,26,true);
            Note(id==7?(_airBusy?"获取空气质量":_airStarted?"暂无空气质量数据":"空气质量指数"):id==3?"未来 24 小时资料不完整":"暂无数据",
                id==7?(_airBusy?"US AQI · CAMS 模型":"点击查看数据来源或重试。"):id==3?"近 15 分钟 "+Formatted(w.Precipitation," mm"):"其余指标仍可查看。","");
        } else switch(id){
            case 0:
                T(Degrees(value),110,82,35,true,false,177,TextAlignment.Right);
                Note(trend("气温"),$"今天最高 {Degrees(day.High)}，最低 {Degrees(day.Low)}。"+Later("°"),Degrees(value));
                break;
            case 1:
                var diff=Math.Round(DegreesValue(value),MidpointRounding.AwayFromZero)-
                         Math.Round(DegreesValue(w.Temperature),MidpointRounding.AwayFromZero);
                var contrast=Math.Abs(diff)<.5?"与气温相近":$"比气温{(diff<0?"低":"高")} {Math.Abs(diff):0}°";
                T(contrast,6,80,14,false,true);
                T("体感",6,112,14,true);T(Degrees(value),45,98,30,true);
                T("气温",169,112,14,true);T(Degrees(w.Temperature),210,98,30,true);
                Note(trend("体感温度"),Later("°") is {Length:>0} expected?expected:contrast,Degrees(value));
                break;
            case 2:
                Mid(value switch{<10=>"晴空",<30=>"少云",<70=>"多云",<90=>"大部多云",_=>"阴天"},57,18,true);
                Note($"云量 {value:0}%",Later("%","0") is {Length:>0} cloud?cloud:"当前天空被云层覆盖的比例。",Describe(w.Code));
                break;
            case 3:
                Mid($"{value:0.#} mm",42,27,true);Mid("未来 24 小时",85,13);
                var start=next.FirstOrDefault(h=>h.Precipitation>=.1);
                Note(value<.1?"无明显降水":"预计有降水","近 15 分钟 "+Formatted(w.Precipitation," mm")+"。"+(start!=null?$"{start.Time:HH:mm} 前一小时有降水。":""),$"24 小时累计 {value:0.#} mm");
                break;
            case 4:
                T("北",69,1,13,true);T("南",69,121,13,true);T("西",8,61,13,true);T("东",132,61,13,true);
                T(w.HasDirection && value>=.5?$"{Direction(w.WindDirection)}  {w.WindDirection}°":"—",164,8,14,true);
                T($"{value:0.#}",164,32,27,true);T("km/h",240,45,12,false,true);
                T(Formatted(now.Gust),164,76,26,true);T("阵风",241,89,12,false,true);
                Note(SpeedLevel(value),$"阵风 {Formatted(now.Gust," km/h")}。"+Later(" km/h"),$"{value:0.#} km/h");
                break;
            case 5:
                T($"{value:0}%",174,6,32,true);T("相对湿度",176,51,14,false,true);
                T(Degrees(now.DewPoint),174,73,30,true);T("露点",176,115,14,false,true);
                Note(trend("湿度",2),$"相对湿度 {value:0}%。"+Later("%","0"),$"露点 {Degrees(now.DewPoint)}");
                break;
            case 6:
                Mid($"{value:0.#}",50,32,true);
                var peak=today.Where(h=>double.IsFinite(h.Uv)).MaxBy(h=>h.Uv);
                Note(value switch{<3=>"低",<6=>"中等",<8=>"高",<11=>"很高",_=>"极高"},
                    peak!=null?$"今日峰值 {peak.Uv:0.#}，出现在 {peak.Time:HH:mm}。":"当日峰值暂无。",$"指数 {value:0.#}");
                break;
            case 7:
                T("US AQI",202,0,12,true,true,94,TextAlignment.Right);
                Mid($"{value:0}",48,33,true);
                Note(AirReading.Grade(value)+(_air!.Stale?" · 历史缓存":""),$"PM2.5  {Formatted(air!.Pm25??double.NaN," µg/m³")}\nCAMS  ·  {LocalStamp(air.Time,w.TimeZone)}",$"US AQI {value:0}");
                break;
            case 8:
                Mid($"{value:0.#} km",100,27,true);
                Note(value switch {<1=>"能见度很低",<5=>"能见度较低",<10=>"能见度一般",_=>"视野清晰"},Later(" km") is {Length:>0} visibility?visibility:"水平能见距离。",$"{value:0.#} km");break;
            case 9:
                T($"{value:0}",8,80,32,true);T($"hPa   {w.Time:HH:mm}",105,98,14,false,true);
                Note(trend("气压"),"海平面气压。"+Later(" hPa","0"),$"{value:0} hPa");break;
            case 10:
                var duration=day.Sunset-day.Sunrise;
                var length=duration is {TotalMinutes:>0} span?$"白昼时长  {span.Hours} 小时 {span.Minutes} 分钟":"日出日落资料不完整";
                Mid(length,109,14,true);
                Note($"日出  {SunTime(day.Sunrise)}      日落  {SunTime(day.Sunset)}",w.IsDay?"当前为白天，时间按当地显示。":"当前为夜间，时间按当地显示。",length);break;
            case 11:
                Note(moon.Name,$"照亮 {moon.Lit:P0}  ·  当地傍晚估算",moon.Waxing?"渐盈":"渐亏");break;
        }
        DrawMeter(tile,id,w,value,trace,moon);
        AutomationProperties.SetName(tile.Button,detail+"。"+(TileMetrics[id].HasValue?"查看逐时预报":"打开详情"));
        ToolTipService.SetToolTip(tile.Button,detail);
    }

    private void ShowInstrument(int id,Button anchor)
    {
        if(_vm.Report is not {} w)return;
        var panel=new StackPanel {Spacing=9,Width=274,RequestedTheme=Root.RequestedTheme};
        void Line(string label,bool bold=false){
            var t=Text(label,bold?16:14,bold);
            t.TextTrimming=TextTrimming.None;t.TextWrapping=TextWrapping.Wrap;
            panel.Children.Add(t);
        }
        Line(TileNames[id]+"  ·  "+w.City.Name,true);
        if(id==7) {
            if(_air?.Value is {} air){
                Line($"US AQI  {air.Index:0}   {AirReading.Grade(air.Index)}",true);
                Line(LocalStamp(air.Time,w.TimeZone)+(_air.Stale?"  ·  缓存":"  ·  模型时刻"));
                foreach(var (name,x) in new (string,double?)[]{("PM2.5",air.Pm25),("PM10",air.Pm10),("臭氧",air.Ozone),
                    ("二氧化氮",air.Nitrogen),("二氧化硫",air.Sulphur),("一氧化碳",air.Carbon)})
                    if(x.HasValue)Line($"{name}    {x:0.#} µg/m³");
            }
            else Line(_airBusy?"正在更新指数…":"暂无空气质量数据。");
            Line("Open-Meteo · CAMS 区域模型估算。指数采用美国标准，可能与附近监测站读数不同。");
            if(_air==null || _air.Stale){
                var retry=new Button{Content="重试",IsEnabled=!_airBusy};
                retry.Click+=(_,_)=>{_dayPopup.Hide();_=LoadAir();};
                panel.Children.Add(retry);
            }
        }else if(id==10){
            foreach(var d in w.Days.Take(5))Line($"{d.Date:M月d日}    ↑ {SunTime(d.Sunrise)}     ↓ {SunTime(d.Sunset)}");
            Line("日出 ↑    日落 ↓    ·    "+w.TimeZone);
        }else{
            foreach(var d in _timeline.Dates.Skip(_timeline.Today).Take(6)){
                var evening=_timeline.Samples[d.Range.First..d.Range.Limit].MinBy(h=>Math.Abs(h.Time.Hour-18))!;
                var phase=MoonPhase.At(evening.Instant);
                Line($"{d.Date:M月d日}    {phase.Name}    {phase.Lit:P0}");
            }
            Line("按当地接近 18 时的月相估算受光比例。");
        }
        ShowWeatherPopup(anchor, panel);
    }
}
