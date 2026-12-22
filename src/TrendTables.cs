using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Windows.Foundation;
using Oblivious.Core;
namespace Oblivious;
public sealed partial class TrendView
{
    void RenderTables(){
        void Table(Grid g,string[] head,bool left){
            g.Children.Clear();g.ColumnDefinitions.Clear();g.RowDefinitions.Clear();
            double[] size=left?[1.45,1,1]:[1.95,1,1,1];
            foreach(var f in size)g.ColumnDefinitions.Add(new(){Width=new GridLength(f,GridUnitType.Star)});
            for(int r=0;r<5;r++){
                g.RowDefinitions.Add(new(){Height=GridLength.Auto,MinHeight=r==0?46:45});
                var strip=new Border{Background=contrast?Card:Ink(light?0x112944:0xFAFEFF,r==0?(byte)12:(byte)0),CornerRadius=r==0?new(14,14,0,0):new(0)};
                Grid.SetColumnSpan(strip,head.Length);At(g,strip,0,r);
                if(r>=2 || r==1 && contrast){
                    var line=new Border{Height=1,Background=Divider,VerticalAlignment=VerticalAlignment.Top,Margin=new(16,0,16,0)};
                    Grid.SetColumnSpan(line,head.Length);At(g,line,0,r);
                }
                int k=r-1;
                if(r!=0&&left)ToolTipService.SetToolTip(strip,info[k].Tip);
                for(int c=0;c<head.Length;c++){
                    var element=new Grid{ColumnSpacing=6,VerticalAlignment=VerticalAlignment.Center,
                        Margin=new(c==0?(tiny?9:16):4,5,c==head.Length-1?7:3,5)};
                    if(r>0 && c==0 && left){
                        element.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
                        element.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
                    }
                    string content;
                    if(r==0)content=head[c];
                    else if(left){
                        if(c==0){
                            var icon=WeatherSymbols.Create(k<2?0:k==2?4:2,false,light);
                            if(icon is Shape glyph)glyph.Stroke=palette?.Text??Ink(k switch{0=>0xF97C60,1=>0x559AFF,2=>0x2CADF6,_=>light?0x1578A9:0xA7DBFB});
                            element.Children.Add(new Viewbox{Width=tiny?14:18,Height=tiny?14:18,Child=icon});
                        }
                        content=c==0?info[k].Title:c==1?info[k].Period:info[k].Normal;
                    }else{
                        var v=stats[k];
                        content=c==0?v.Label:(c==1?v.Max:c==2?v.Average:v.Min)?.ToString("0.##")??"—";
                    }
                    string display=content;
                    if(tiny && scale>1.5)
                        display=display.Replace("过去 12 个月","近12个月").Replace("的月份","月")
                            .Replace("的一天","日").Replace("公里/小时","km/h");
                    if(tiny && scale>1.8 && !left && r==0 && c>0)
                        display=content.TrimEnd('值');
                    var label=Text(display,tiny?12:r==0?14:13.5,r==0?Soft:Fore,r==0||c==0);
                    label.TextTrimming=TextTrimming.None;
                    label.TextWrapping=TextWrapping.Wrap;
                    if(element.ColumnDefinitions.Count>0)Grid.SetColumn(label,1);
                    element.Children.Add(label);At(g,element,c,r);
                    if(r==0&&c==0)AutomationProperties.SetHeadingLevel(label,AutomationHeadingLevel.Level2);
                    if(left&&r>0){
                        ToolTipService.SetToolTip(element,info[k].Tip);
                        AutomationProperties.SetName(element,info[k].Title+" "+head[c]+" "+content);
                    }
                    else AutomationProperties.SetName(element,r>0&&c!=0?stats[k].Label+" "+head[c]+" "+content:content);
                }
            }
        }
        string time=range.Title;
        Table(InfoTable,["天气信息",time,"常年同期"],true);
        AutomationProperties.SetHelpText(InfoFocus,string.Join("。",info.Select(i=>i.Tip)));
        AutomationProperties.SetHelpText(SummaryFocus,string.Join("。",stats.Select(i=>$"{i.Label} 最大 {i.Max:0.##}，平均 {i.Average:0.##}，最小 {i.Min:0.##}")));
        Table(StatsTable,["每日摘要"+(tiny?"":" ("+time+")"),"最大值","平均值","最小值"],false);
    }
    void BuildLegend(){
        var selectedType=types.FirstOrDefault(t=>t.FocusState==FocusState.Keyboard)?.Tag;
        var selectedInput=inputs.FirstOrDefault(c=>c.FocusState==FocusState.Keyboard);
        inputs.Clear();types.Clear();Legend.Children.Clear();Legend.RowDefinitions.Clear();Legend.ColumnDefinitions.Clear();
        var items=new List<FrameworkElement>();
        Legend.Visibility=Visibility.Visible;
        if(metric==1){
            string[] opts=["雨量","降雪","总降水"];
            var radio=Flow(tiny?6:narrow?14:16);
            for(int k=0;k<3;k++){
                int id=(k+1)%3;
                var r=new RadioButton{GroupName="PrecipSource",Content=opts[k],Padding=new(5,7,0,0),MinWidth=0,FontSize=12,IsChecked=id==water,Tag=id};
                r.Checked+=(_,_)=>{if(water!=id && ready){water=id;RefreshPlot();}};
                types.Add(r);radio.Children.Add(r);
            }
            radio.HorizontalAlignment=HorizontalAlignment.Left;items.Add(radio);
        }
        void Key(string title,int rgb,bool state,Action<bool> set,string hint,bool dash=false,bool block=false){
            var legend=Flow(5);
            if(block)legend.Children.Add(new Border{Width=14,Height=8,Background=palette?.Disabled??Ink(rgb,105)});
            else{
                var line=new Line{X1=0,X2=13,Y1=2,Y2=2,Height=4,Width=14,Stroke=palette==null?Ink(rgb):rgb==0x1677FF?palette.Link:palette.Text,StrokeThickness=1.7,VerticalAlignment=VerticalAlignment.Center};
                if(dash)line.StrokeDashArray=new DoubleCollection{1.25,1.3};
                legend.Children.Add(line);
            }
            legend.Children.Add(Text(title,12.5,Soft));
            var check=new CheckBox{Content=legend,IsChecked=state,MinWidth=0,Padding=new(6,5,0,0),MinHeight=32};
            AutomationProperties.SetName(check,title);
            AutomationProperties.SetHelpText(check,hint);
            ToolTipService.SetToolTip(check,hint);
            void Change(object sender,RoutedEventArgs args){
                set(check.IsChecked==true);
                spec=spec with{High=upper,Low=lower,Normal=average,Future=future,Band=band&&!total};
                Draw();
            }
            check.Checked+=Change; check.Unchecked+=Change;
            inputs.Add(check);items.Add(check);
        }
        if(metric==0)Key("每日最低温",0x1677FF,lower,v=>lower=v,"每日最低温");
        Key(metric==0?"每日最高温":metric==1?total?"累计量":"逐日量":"每日平均值",Accent,upper,v=>upper=v,"显示或隐藏每日数据");
        if(range.End>=data.Today)Key("预报",Accent,future,v=>future=v,"按实际可用日期显示模型预报",true);
        if(data.HasClimate)Key(metric==1&&total?"常年累计":"常年均值",light?0x27304E:0xFFFFFF,average,v=>average=v,"1991–2020 年同期均值",true);
        if(data.HasClimate&&!total)Key("常年范围",light?0x365471:0xCBD2DF,band,v=>band=v,
            metric==0?"历史同期最低气温第 10 百分位至最高气温第 90 百分位":"历史同期第 10 至第 90 百分位",false,true);
        bool wrapRadio=metric==1&&layout<3;
        int columns=wrapRadio?(tiny?2:4):narrow?tiny?2:3:items.Count;
        
        for(int i=0;i<columns;i++){
            double weight=metric==1&&i==0&&!wrapRadio?2.15:1;
            Legend.ColumnDefinitions.Add(new(){Width=new GridLength(weight,GridUnitType.Star)});
        }
        int pos=0;
        foreach(var item in items){
            if(pos%columns==0)Legend.RowDefinitions.Add(new(){Height=GridLength.Auto});
            At(Legend,item,pos%columns,pos/columns);
            int span=wrapRadio&&pos==0?columns:1;
            Grid.SetColumnSpan(item,span);pos+=span;
        }
        if(selectedType!=null)types.FirstOrDefault(t=>Equals(t.Tag,selectedType))?.Focus(FocusState.Keyboard);
        else if(selectedInput!=null)inputs.FirstOrDefault(c=>AutomationProperties.GetName(c)==AutomationProperties.GetName(selectedInput))?.Focus(FocusState.Keyboard);
    }
    ContentDialog? method;
    async Task Explain(){
        if(method!=null)return;
        var list=new StackPanel{Spacing=10};
        void Note(string line){
            var t=Text(line,14,Fore);t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;list.Children.Add(t);
        }
        Note(range.Rows.Length==0?"当前范围暂时没有可统计的逐日数据。":
            $"{range.Begin:yyyy 年 M 月 d 日} 至 {range.StatEnd:yyyy 年 M 月 d 日}，覆盖 {range.Rows.Length} 天。"+(range.OnlyForecast?"该时段只含预报，统计仅供参考。":"两张表仅统计已结束日期。图中今天及以后的虚线是预报，未计入表格。"));
        Note("年度视图按月份比较日均气温、平均相对湿度和平均风速。过去 12 个月的首尾同名月份合并计算。月视图按天比较最高温、最低温、日均相对湿度和日均风速。");
        Note("常年同期采用 1991–2020 年相同月日。阴影范围为第 10 至第 90 百分位，气温取最低温下界和最高温上界，表示历史分布。");
        Note("总降水量和雨量以毫米表示，降雪深度以厘米表示。累计从所选区间首日开始。风向代表当天主导来向。每日摘要始终使用总降水量和 10 米日平均风速。");
        Note("按城市当地日期统计。ERA5 历史资料尚未发布时使用归档预报。缺测日期不参与对应指标的统计，累计量遇到缺测不再延伸。");
        Note("资料来源为 Open-Meteo 和 Copernicus ERA5。风向是主导风向，日均风速单位为 km/h。");
        method=new ContentDialog{Title="统计说明",XamlRoot=Root.XamlRoot,RequestedTheme=Root.RequestedTheme,CloseButtonText="关闭",Content=new ScrollViewer{Content=list,MaxHeight=Math.Max(205,Root.ActualHeight-230)}};
        try{await method.ShowAsync();}finally{method=null;}
    }
}
