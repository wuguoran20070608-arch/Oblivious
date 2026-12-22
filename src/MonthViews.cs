using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

using Oblivious.Core;
namespace Oblivious;
public sealed partial class MonthlyView
{
    FrameworkElement DayTile(DateCell cell){
        bool today=cell.Date==data.CapturedDay;
        bool avg=cell.Kind==Basis.Climate;
        var g=new Grid{Margin=Wide?new(7,2,5,4):new(1,2,1,2)};
        var date=Label(cell.Date.Day.ToString(),Tiny?11:14,false,Muted);
        date.VerticalAlignment=VerticalAlignment.Top;date.HorizontalAlignment=HorizontalAlignment.Left;
        date.Margin=Wide?new(0):new(Tiny?1:4,0,0,0);
        g.Children.Add(date);
        if(avg){
            var badge=Label(Tiny?"均":Narrow?"均值":"平均值",Narrow?10:12,false,Muted);
            badge.Opacity=contrast?1:.83;badge.HorizontalAlignment=HorizontalAlignment.Right;badge.VerticalAlignment=VerticalAlignment.Top;
            badge.Margin=new(0,1,Tiny?1:4,0);g.Children.Add(badge);
        }
        var dataRow=new StackPanel{Orientation=Wide?Orientation.Horizontal:Orientation.Vertical,Spacing=Wide?10:0,
            Margin=Wide?new(0,11,0,0):new(0,Tiny?13:16,0,0),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        if(!cell.HasData){dataRow.Children.Add(Label("—",16,false,Muted));}
        else{
            if(cell.Code is int code)dataRow.Children.Add(ForecastIcon(code,true,Wide?48:Tiny?26:33));
            else dataRow.Children.Add(NormalIcon(cell,Wide?47:Tiny?25:33));
            var temps=new StackPanel{Orientation=Wide||Tiny?Orientation.Vertical:Orientation.Horizontal,Spacing=Wide||Tiny?0:5,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            foreach(double t in new[]{cell.High,cell.Low}){
                var v=Label(Temperature(t),Wide?18:Tiny?12:14,true,Fore);
                v.HorizontalAlignment=Wide?HorizontalAlignment.Right:HorizontalAlignment.Center;
                if(t==cell.Low && !contrast)v.Opacity=.90;
                temps.Children.Add(v);
            }
            dataRow.Children.Add(temps);
        }
        g.Children.Add(dataRow);
        return new Border{Child=g,CornerRadius=new(6),BorderThickness=new(2),
            BorderBrush=today?palette?.Link??Ink(light?0xB67F00:0xFFD548):Ink(0,0),
            Background=today?palette?.Surface??Ink(light?0xFFF4CB:0x38405F):Ink(0,0)};
    }
    FrameworkElement NormalIcon(DateCell d,double size){
        var modes=data.Statistic(d.Date).modes;
        // Keep the same visual language as an ordinary day, but carry the explicit average label.
        if(modes.Length==0)return Label("—",14,false,Muted);
        if(modes.Length==1)return ForecastIcon(modes[0],true,size);
        var pair=new Grid{Width=size,Height=size};
        for(int i=0;i<2;i++){
            var icon=ForecastIcon(modes[i],true,size*.66);
            icon.HorizontalAlignment=i==0?HorizontalAlignment.Left:HorizontalAlignment.Right;
            icon.VerticalAlignment=i==0?VerticalAlignment.Top:VerticalAlignment.Bottom;
            pair.Children.Add(icon);
        }
        return pair;
    }
    string ModalText(DateCell c){
        var stats=data.Statistic(c.Date);
        if(stats.modes.Length==0)return "常见天气类型缺测";
        string words=string.Join("、",stats.modes.Select(code=>(c with{Code=code}).Condition).Distinct());
        return stats.modes.Length==1?$"常见天气为{words}（{stats.count}/{c.Samples} 年）":$"并列常见天气为{words}（各 {stats.count}/{c.Samples} 年）";
    }
    string Description(DateCell c){
        string header=$"{c.Date:M月d日} {Weekday(c.Date)} · {c.Source}";
        if(!c.HasData)return header;
        string desc=$"{(c.Kind==Basis.Climate?ModalText(c):c.Condition)}  {Temperature(c.High,true)} / {Temperature(c.Low,true)}";
        string source=c.Kind==Basis.Climate?$"历史降水频率 {c.WetFraction:P0}":c.Mm.HasValue?$"日累计降水 {c.Mm:0.#} mm":"日累计降水量缺测";
        return $"{header}\n{desc}\n{source}";
    }
    void RenderSummary(Summary s){
        bool provenance=layout==4;
        double size=Wide?180:Narrow?132:158;
        RingContent.Child=MonthRing.Create(first.Year,first.Month,s.Dry,s.Wet,s.Missing,size,light,palette);
        AutomationProperties.SetName(RingContent.Child,$"{first.Year}年{first.Month}月，"+(s.Estimated?"估计":"")+$"无明显降水 {s.Dry} 天，雨雪 {s.Wet} 天，缺测 {s.Missing} 天");
        Ring.Margin=Tiny?new(0,4,0,8):Wide?new(20,4,42,4):Narrow?new(0,2,17,2):new(10,4,30,4);
        Grid.SetColumnSpan(Ring,Tiny?3:1);Ring.HorizontalAlignment=HorizontalAlignment.Center;
        Grid.SetColumn(Stats,Tiny?0:1);Grid.SetRow(Stats,Tiny?1:0);
        Grid.SetColumnSpan(Stats,Tiny?3:provenance?1:2);
        Stats.Margin=Tiny?new(14,0,6,0):new(0);
        Stats.RowSpacing=Wide?17:10;
        Stats.Children.Clear();
        string prefix=s.Estimated?"约 ":"";
        bool has=s.Dry+s.Wet>0;
        bool compact=Tiny && scale>1.5;
        string[] titles=[compact?"无明显降水":"无明显降水天数",compact?"雨雪":"雨雪天数","平均最高气温","平均最低气温"];
        string[] nums=[has?prefix+s.Dry:"—",has?prefix+s.Wet:"—",Temperature(s.High),Temperature(s.Low)];
        for(int i=0;i<4;i++){
            var p=new StackPanel{Spacing=3,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Bottom};
            var label=new Grid{ColumnSpacing=5};
            label.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
            label.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
            FrameworkElement marker=i<2?Circle(6,(i==0?palette?.Text:palette?.Link)??Ink(i==0?0xFF9A29:0x24ACFF)):Label(i==2?"↑":"↓",14,true,Muted);
            marker.VerticalAlignment=VerticalAlignment.Center;
            label.Children.Add(marker);
            var title=Label(titles[i],Narrow?13:Wide?16:15,true,Muted);
            title.TextWrapping=TextWrapping.Wrap;
            Grid.SetColumn(title,1);
            label.Children.Add(title);p.Children.Add(label);
            p.Children.Add(Label(compact && has && i<2 ? nums[i]+" 天" : nums[i],Narrow?15:17,true));
            At(Stats,p,i%2,i/2);
        }
        var counts=new List<(string name,int count)>{("ERA5 再分析",s.History),("归档预报",s.Archive),("逐日预报",s.Forecast),("常年均值",s.Climate),("降水缺测",s.Missing)};
        Counts.Children.Clear();
        foreach(var item in counts.Where(a=>a.count>0)){
            var row=new Grid();
            row.Children.Add(Label(item.name,13,false,Muted));
            var number=Label(item.count+" 天",13,true);
            number.HorizontalAlignment=HorizontalAlignment.Right;row.Children.Add(number);
            Counts.Children.Add(row);
        }
        Counts.Children.Add(Label($"气温覆盖 {s.TempCount} 天",12,false,Muted));
        if(s.Estimated)Counts.Children.Add(Label("均值日图标表示往年常见天气",12,false,Muted));
        else Counts.Children.Add(Label("降水日按 ≥ 0.1 mm 统计",12,false,Muted));
        Origins.Width=207*scale;
        Origins.Visibility=Show(provenance);
        Origins.Padding=new(14,0,14,0);
        Breakdown.Visibility=Show(!provenance);
        Breakdown.Text=$"气温覆盖 {s.TempCount}\u00a0天   ·   "+string.Join("   ·   ",counts.Where(a=>a.count>0).Select(a=>$"{a.name} {a.count}\u00a0天"))+
            (s.Estimated?"\n均值日图标表示往年常见天气":"");
    }
    ContentDialog? dialog;
#if VERIFY
    internal ContentDialog? ActiveDialog=>dialog;
#endif
    async Task OpenDay(DateCell c,Button button){
        if(dialog!=null)return;
        var stack=new StackPanel{Spacing=13,MinWidth=210};
        var line=new StackPanel{Orientation=scale>1.4?Orientation.Vertical:Orientation.Horizontal,Spacing=scale>1.4?6:16};
        if(c.HasData){
            line.Children.Add(c.Code is int code?ForecastIcon(code,true,58):NormalIcon(c,54));
            var values=new StackPanel{Spacing=4};
            values.Children.Add(Label(c.Condition,15,true));
            var temps=Label($"{Temperature(c.High,true)} / {Temperature(c.Low,true)}",24,true);
            temps.TextWrapping=TextWrapping.Wrap;
            values.Children.Add(temps);
            line.Children.Add(values);stack.Children.Add(line);
        }
        void Detail(string text){
            var t=Label(text,14,false,Muted);t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;stack.Children.Add(t);
        }
        Detail(c.Source+"   ·   "+PlaceName+"   ·   "+Unit);
        if(c.Kind==Basis.Climate){
            Detail(ModalText(c)+"。");
            Detail($"1991–2020 年同月同日共有 {c.Samples} 份样本。历史降水频率为 {c.WetFraction:P0}，温度显示常年平均最高和最低气温。");
            Detail("该日超出逐日预报范围，暂时只能查看历史气候参考。");
        }else if(c.HasData){
            Detail(c.Mm.HasValue?$"日累计降水量  {c.Mm:0.#} mm":"日累计降水量缺测");
            Detail(c.Kind switch {
                Basis.History=>"ERA5 历史再分析，可能与气象站观测不同。",
                Basis.Archive=>"归档的天气模型预报，可能与气象站观测不同。",
                _=>IsCached?"使用缓存的逐日预报。":"与首页和每小时预报采用同一次更新。"});
        }
        dialog=new ContentDialog{XamlRoot=Root.XamlRoot,RequestedTheme=Root.RequestedTheme,
            Title=$"{c.Date:yyyy年M月d日}   {Weekday(c.Date)}",CloseButtonText="关闭",Content=stack};
        if(CanOpen(c.Date))dialog.PrimaryButtonText="查看逐时预报";
        if(!c.HasData)Detail("该日暂无可用资料。可稍后刷新或加载常年值。");
        try{
            if(await dialog.ShowAsync()==ContentDialogResult.Primary && CanOpen(c.Date)){
                var focus=cells.FirstOrDefault(b=>b.Tag is DateOnly d && d==c.Date)??button;
                Requested?.Invoke(c.Date,focus);
            }
        }catch(System.Runtime.InteropServices.COMException){}finally{dialog=null;}
    }
}
