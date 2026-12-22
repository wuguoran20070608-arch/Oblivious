using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Windowing;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using FontWeights=Microsoft.UI.Text.FontWeights;
using Oblivious.Core;
namespace Oblivious;
public sealed partial class TrendView:UserControl
{
    private Series data=null!;
    private HighContrastPalette? palette;
    private bool contrast=>palette!=null;
    private double scale=1;
    private string _status="";
    internal FrameworkElement InfoSection=>InfoCard;
    internal FrameworkElement SummarySection=>SummaryCard;
    internal Control YearPicker=>Year;
    internal Control InfoTarget=>InfoFocus;
    internal Control SummaryTarget=>SummaryFocus;
    internal int SelectedYear=>year;
    internal int SelectedMonth=>month;
    internal Action? PeriodChanged;
    internal Action? RetryRequested;
    internal Action<DateOnly,Control>? DateRequested;
    internal Func<DateOnly,bool>? CanOpen;
    internal void SetBook(DailyBook book,bool reset)
    {
        if (years.Length == 0) SetupFilters();
        data=new(book);
        int end=book.Start.AddMonths(11).Year;
        if(years.Length==0 || years[1]!=end){
            adjust=true;
            years=[0,..Enumerable.Range(1991,end-1990).Reverse()];
            Year.Items.Clear();
            foreach(int y in years)Year.Items.Add(Option(y==0?"过去 12 个月":y+" 年"));
            adjust=false;
        }
        if(reset || year>end){year=month=0;_status="";RetryHistory.Visibility=Visibility.Collapsed;}
        ready=IsLoaded;
        if(ready && layout<0)Adapt(false);
        SelectPeriod(year,month,false);
    }
    internal void Configure(bool isLight,bool f,HighContrastPalette? high,double textScale)
    {
        if((light,fahr,palette,scale)==(isLight,f,high,textScale))return;
        light=isLight;fahr=f;palette=high;scale=textScale;layout=-1;
        if(ready && data!=null)Adapt();
    }
    internal void SetStatus(string message,bool retry=false)
    {
        _status=message;
        RetryHistory.Visibility=Show(retry);
        UpdateSource();
    }
    private void UpdateSource()
    {
        if(range==null)return;
        int expected=range.StatEnd.DayNumber-range.Begin.DayNumber+1;
        var count=range.Rows.Length==expected?$"{expected} 天":$"已记录 {range.Rows.Length} / {expected} 天";
        var coverage=range.Rows.Length==0?"所选时段暂无逐日数据":
            $"{(range.OnlyForecast?"预报":"已结束日期")}  {range.Begin:yyyy/MM/dd} – {range.StatEnd:yyyy/MM/dd}  ·  {count}";
        Source.Text=(_status==""?"":_status+"  ·  ")+coverage+
            (data.HasClimate?"  ·  常年同期 1991–2020":"  ·  尚无常年参照")+"  ·  Open-Meteo / ERA5";
    }
    internal void ClearPointer()=>Clear();
#if VERIFY
    internal PlotSpec PlotData=>spec;
    internal SummaryRow[] TestStats=>stats;
    internal WindowData SelectedRange=>range;
    internal IReadOnlyList<Button> TestTabs=>tabs;
    internal void TestRain(bool sum,int kind) {water=kind;SetTotal(sum);}
    internal void TestPoint(int index){pinned=true;Inspect(index);}
#endif
    readonly string[] metrics=["气温","降水","湿度","风速"];
    static readonly int[] accents=[0xF03025,0x4FA6FF,0x85FCE1,0x84DFFF];
    static readonly int[] symbols=[0,1,4,2];
    private int[] years=[];
    readonly List<Button> tabs=[];
    readonly List<(Border Pill,Microsoft.UI.Xaml.Shapes.Shape Icon,TextBlock Label)> tabVisuals=[];
    readonly List<CheckBox> inputs=[];
    readonly List<RadioButton> types=[];
    PlotSpec spec=default!;
    WindowData range=default!;
    SummaryRow[] stats=[];
    Ranking[] info=[];
    int metric,water,cursor=-1;
    int year,month,layout=-1;
    bool ready,adjust,light,fahr,total,pinned;
    bool upper=true,lower=true,average=true,band,future=true;
    bool narrow=>layout<2;
    bool tiny=>layout==0;
    int Accent=>light?new[]{0xCC3923,0x106CB4,0x028577,0x126DAD}[metric]:accents[metric];
    string Unit=>metric switch{0=>fahr?"°F":"°C",1=>water==2?"cm":"mm",2=>"%",_=>"km/h"};
    SolidColorBrush Fore=>palette?.Text??Ink(light?0x1C2C42:0xFAFBFF);
    SolidColorBrush Soft=>contrast?Fore:Ink(light?0x44597A:0xC2CDE5);
    SolidColorBrush Card=>palette?.Surface??Ink(light?0xFFFFFF:0x242B4B);
    SolidColorBrush Divider=>palette?.Text??Ink(light?0x1B4063:0xDBE7FF,30);
    static SolidColorBrush Ink(int color,byte alpha=255)=>new(Color.FromArgb(alpha,(byte)(color>>16),(byte)(color>>8),(byte)color));
    static Visibility Show(bool on)=>on?Visibility.Visible:Visibility.Collapsed;
    static TextBlock Text(string s,double size,Brush b,bool bold=false)=>new(){
        Text=s,FontSize=size,Foreground=b,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    static void At(Grid g,FrameworkElement e,int x,int y=0){Grid.SetColumn(e,x);Grid.SetRow(e,y);g.Children.Add(e);}
    static StackPanel Flow(double gap)=>new(){Orientation=Orientation.Horizontal,Spacing=gap,VerticalAlignment=VerticalAlignment.Center};
    static void DescribeItem(FrameworkElement e,string text){
        AutomationProperties.SetName(e,text);ToolTipService.SetToolTip(e,text);
    }
    static ComboBoxItem Option(string title){
        var group=Flow(7);
        group.Children.Add(new FontIcon{Glyph="\uE787",FontSize=12});
        group.Children.Add(new TextBlock{Text=title,FontSize=13,VerticalAlignment=VerticalAlignment.Center});
        var opt=new ComboBoxItem{Content=group,Tag=title};
        AutomationProperties.SetName(opt,title);return opt;
    }
    public TrendView() => InitializeComponent();

    private void SetupFilters()
    {
        RetryHistory.Click+=(_,_)=>RetryRequested?.Invoke();
        foreach(string m in Series.Names)Month.Items.Add(Option(m));
        Month.SelectedIndex=0;
        Year.SelectionChanged+=(_,_)=>{
            if(adjust||!ready||Year.SelectedIndex<0)return;
            int y=years[Year.SelectedIndex];SelectPeriod(y,y==0?0:month);
        };
        Month.SelectionChanged+=(_,_)=>{
            if(adjust||!ready||Month.SelectedIndex<0)return;
            int m=Month.SelectedIndex;SelectPeriod(year==0&&m>0?data.Today.Year:year,m);
        };
        for(int i=0;i<4;i++){
            var icon=(Microsoft.UI.Xaml.Shapes.Shape)WeatherSymbols.Create(symbols[i],false);
            var view=new Viewbox{Width=16,Height=16,Child=icon};
            var label=Text(metrics[i],14,Fore);
            var row=Flow(5);
            row.HorizontalAlignment=HorizontalAlignment.Center;
            row.Children.Add(view);row.Children.Add(label);
            var pill=new Border{CornerRadius=new(17),Child=row,Padding=new(2,3,2,3)};
            var b=new Button{Content=pill,MinHeight=33,CornerRadius=new(17),Padding=new(0),MinWidth=0,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
                Style=(Style)Application.Current.Resources["SubtleButtonStyle"]};
            tabVisuals.Add((pill,icon,label));
            int k=i;b.Click+=(_,_)=>SelectMetric(k);DescribeItem(b,metrics[i]);
            tabs.Add(b);Tabs.Children.Add(b);
        }
        Sum.Click+=(_,_)=>SetTotal(true);PerDay.Click+=(_,_)=>SetTotal(false);
        Method.Click+=async (_,_)=>await Explain();
        Reset.Click+=(_,_)=>{water=0;total=false;SelectMetric(0);SelectPeriod(0,0);};
        Stage.SizeChanged+=(_,_)=>Draw();
        Loaded+=(_,_)=>{if(data==null)return;ready=true;layout=-1;Adapt();};
        OpenHour.Click+=(_,_)=>{
            if(spec!=null && cursor>=0 && cursor<spec.Dots.Length && CanOpen?.Invoke(spec.Dots[cursor].Date)==true)
                DateRequested?.Invoke(spec.Dots[cursor].Date,Year);
        };
        Root.SizeChanged+=(_,_)=>{if(ready)Adapt();};
        Stage.PointerMoved+=(_,e)=>{if(!pinned)Inspect(Closest(e.GetCurrentPoint(Stage).Position.X));};
        Stage.PointerExited+=(_,_)=>{if(!pinned)Clear();};
        Stage.Tapped+=(_,e)=>{
            int i=Closest(e.GetPosition(Stage).X);
            if(ReferenceEquals(e.OriginalSource,OpenHour))return;
            if(pinned&&cursor==i)Clear();
            else{pinned=true;cursor=-1;Inspect(i);Stage.Focus(FocusState.Programmatic);}
        };
        Stage.KeyDown+=(_,e)=>{
            if(spec==null || spec.Dots.Length==0)return;
            if(e.Key==VirtualKey.Enter && cursor>=0 && cursor<spec.Dots.Length && CanOpen?.Invoke(spec.Dots[cursor].Date)==true){
                DateRequested?.Invoke(spec.Dots[cursor].Date,Year);e.Handled=true;return;}
            if(e.Key==VirtualKey.Escape){Clear();e.Handled=true;return;}
            if(e.Key is not (VirtualKey.Left or VirtualKey.Right or VirtualKey.Home or VirtualKey.End))return;
            int i=e.Key switch{VirtualKey.Home=>0,VirtualKey.End=>spec.Dots.Length-1,VirtualKey.Right=>cursor+1,_=>cursor<0?spec.Dots.Length-1:cursor-1};
            pinned=true;Inspect(Math.Clamp(i,0,spec.Dots.Length-1));e.Handled=true;
        };
    }
    internal void SelectPeriod(int yr,int m,bool notify=true){
        adjust=true;year=yr;month=m;
        Year.SelectedIndex=Array.IndexOf(years,year);Month.SelectedIndex=month;
        if(notify){_status="";RetryHistory.Visibility=Visibility.Collapsed;}
        adjust=false;Reload();
        if(notify)PeriodChanged?.Invoke();
    }
    void SelectMetric(int id){
        metric=id;upper=lower=average=future=true;band=id is 2 or 3;total=false;
        Reload(false);
    }
    void SetTotal(bool value){
        total=value;average=true;
        Reload(false);
    }
    void Adapt(bool redraw=true){
        if(Root.ActualWidth<=1 || data==null)return;
        double w=Root.ActualWidth/scale;
        int next=w<500?0:w<708?1:w<925?2:3;
        MethodLabel.Visibility=Show(w>=305);
        if(next==layout)return;layout=next;
        FilterBar.ColumnDefinitions[0].Width=narrow?new GridLength(1,GridUnitType.Star):GridLength.Auto;
        FilterBar.ColumnDefinitions[1].Width=narrow?GridLength.Auto:new GridLength(1,GridUnitType.Star);
        Dates.MaxWidth=307+Math.Round(165*(scale-1));
        Grid.SetRow(Dates,narrow?1:0);Grid.SetColumn(Dates,narrow?0:1);Grid.SetColumnSpan(Dates,narrow?3:1);
        Dates.Margin=narrow?new(0,10,0,0):new(20,0,0,0);
        Tabs.Spacing=tiny?3:narrow?7:12;
        Grid.SetRow(Period,narrow?1:0);Grid.SetColumn(Period,narrow?0:1);
        Period.Margin=narrow?new(0,7,0,0):new(0);
        Metrics.Padding=narrow?new(9,10,9,10):new(16,11,16,11);
        Legend.Padding=narrow?new(9,3,7,9):new(16,2,10,8);
        Stage.Height=tiny?324:narrow?380:layout==2?410:478;
        Paper.Spacing=narrow?13:20;
        Tables.ColumnSpacing=layout==3?20:0;Tables.RowSpacing=layout==3?0:16;
        Grid.SetRow(SummaryCard,layout==3?0:1);Grid.SetColumn(SummaryCard,layout==3?1:0);
        Grid.SetColumnSpan(InfoCard,layout==3?1:2);Grid.SetColumnSpan(SummaryCard,layout==3?1:2);
        if(redraw)Reload();
    }
    void Reload(bool summary=true){
        if(!ready)return;
        Clear();
        if(summary)range=data.Range(year,month);
        Graph.Background=InfoCard.Background=SummaryCard.Background=Card;
        Rule.Background=Period.BorderBrush=Divider;
        for(int i=0;i<4;i++){
            bool active=i==metric;
            var (pill,icon,label)=tabVisuals[i];
            var ink=active?palette?.SelectedText??Ink(0x202431):Fore;
            pill.Width=(tiny?70:73)+Math.Round(29*(scale-1));
            pill.Background=active?palette?.Selection??Ink(0xFFD349):Ink(0,0);
            icon.Stroke=label.Foreground=ink;
            label.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
            AutomationProperties.SetItemStatus(tabs[i],active?"已选择":"");
            AutomationProperties.SetHelpText(tabs[i],active?"当前图层":"切换图层");
        }
        Period.Visibility=Show(metric==1);
        Period.Background=palette?.Surface??Ink(light?0xE6EFFC:0x1F2441);
        var selected=palette?.Selection??Divider;
        Sum.Background=total?selected:Ink(0,0);PerDay.Background=total?Ink(0,0):selected;
        Sum.Foreground=total?palette?.SelectedText??Fore:Fore;
        PerDay.Foreground=total?Fore:palette?.SelectedText??Fore;
        AutomationProperties.SetItemStatus(Sum,total?"已选择":"");
        AutomationProperties.SetItemStatus(PerDay,total?"":"已选择");
        Sum.FontWeight=total?FontWeights.SemiBold:FontWeights.Normal;
        PerDay.FontWeight=total?FontWeights.Normal:FontWeights.SemiBold;
        if(summary){
            stats=Series.Summary(range,fahr); info=data.Info(range,fahr);
            RenderTables();
            UpdateSource();
        }
        BuildLegend();
        RefreshPlot();
    }
    void RefreshPlot(){
        spec=new(data.Plot(range,metric,water,total,fahr),metric,range.Yearly,light,fahr,upper,lower,average,future,total,
            data.Today,band && !total,Unit);
        Draw();
    }
    void Draw(){
        if(spec==null||Stage.ActualWidth<40||Stage.ActualHeight<50)return;
        Clear();TrendPlot.Draw(Chart,Stage.ActualWidth,Stage.ActualHeight,spec,palette);
        AutomationProperties.SetName(Stage,range.Title+" "+metrics[metric]+"趋势。左右键逐日查看，Esc 收起提示。");
    }
}
