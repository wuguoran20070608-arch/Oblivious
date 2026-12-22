using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using FontWeights=Microsoft.UI.Text.FontWeights;
using Oblivious.Core;
namespace Oblivious;

public sealed partial class MonthlyView:UserControl
{
    static readonly string[] MonthNames=["一月","二月","三月","四月","五月","六月","七月","八月","九月","十月","十一月","十二月"];
    CalendarData data=null!;
    readonly List<Button> tabs=[],cells=[];
    DateOnly first;
    internal string PlaceName="";
    internal bool IsCached;
    internal DateOnly Selection=>first;
    internal FrameworkElement OverviewAnchor=>Overview;
    internal Control StartFocus=>tabs.Count>index?tabs[index]:ReturnMonth;
    internal Control HelpFocus=>Help;
    internal Summary CountsForSelection=>Totals;
    internal IReadOnlyList<Button> DayButtons=>cells;
    internal FrameworkElement CalAnchor=>Cal;
    internal Button TrendButton=>ViewTrends;
    internal Func<int,bool,double,FrameworkElement> ForecastIcon=null!;
    internal Func<DateOnly,bool> CanOpen=null!;
    internal Action<DateOnly,Control>? Requested;
    internal Action<DateOnly>? TrendRequested {get;set;}
    internal Action? ClimateRequested;
    HighContrastPalette? palette;
    bool contrast=>palette!=null;
    double scale=1;
    static SolidColorBrush Ink(int rgb,byte a=255)=>new(Windows.UI.Color.FromArgb(a,(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
    static Microsoft.UI.Xaml.Shapes.Ellipse Circle(double size,Brush brush)=>new(){Width=size,Height=size,Fill=brush};
    Summary Totals=default!;
    bool light,fahrenheit,loaded;
    int layout=-1;
    int index;
    int monthColumns;
    bool Wide=>layout>=3;
    bool Tiny=>layout==0;
    bool Narrow=>layout<=1;
    SolidColorBrush Fore=>palette?.Text??Ink(light?0x182138:0xFFFFFF);
    SolidColorBrush Muted=>contrast?Fore:Ink(light?0x4B5973:0xB8C3DC);
    SolidColorBrush Surface=>palette?.Surface??Ink(light?0xFFFFFF:0x262E4E);
    string Unit=>fahrenheit?"°F":"°C";
    string Temperature(double? value,bool precise=false){
        if(value is not double c)return "—";
        double t=Math.Round(fahrenheit?c*1.8+32:c,precise?1:0,MidpointRounding.AwayFromZero);
        return (t==0?0:t).ToString(precise?"0.#":"0")+"°";
    }
    static string Weekday(DateOnly day)=>"周"+"日一二三四五六"[(int)day.DayOfWeek];
    static Visibility Show(bool visible)=>visible?Visibility.Visible:Visibility.Collapsed;
    static void At(Grid grid,FrameworkElement child,int col,int row=0){
        Grid.SetColumn(child,col);Grid.SetRow(child,row);grid.Children.Add(child);
    }
    TextBlock Label(string text,double size,bool bold=false,Brush? color=null)=>new(){
        Text=text,FontSize=size,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=color??Fore,
        VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    static void Describe(FrameworkElement el,string text){
        ToolTipService.SetToolTip(el,text);AutomationProperties.SetName(el,text);
    }
    static Button SurfaceButton()=>new(){
        Style=(Style)Application.Current.Resources["SubtleButtonStyle"],Padding=new(0),
        Margin=new(0),MinWidth=0,MinHeight=0,BorderThickness=new(0),CornerRadius=new(7),
        HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch,
        VerticalContentAlignment=VerticalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};
    public MonthlyView(){
        InitializeComponent();
        Loaded+=(_,_)=>{loaded=true;Adapt();};
        SizeChanged+=(_,_)=>{if(loaded)Adapt();};
        ReturnMonth.Click+=(_,_)=>Select(0);
        ViewTrends.Click+=(_,_)=>TrendRequested?.Invoke(first);
        LoadClimate.Click+=(_,_)=>ClimateRequested?.Invoke();
        Root.KeyDown+=(_,e)=>{
            if(dialog!=null)return;
            if(e.Key is VirtualKey.PageUp or VirtualKey.PageDown){
                Select(Math.Clamp(index+(e.Key==VirtualKey.PageUp?-1:1),0,11));tabs[index].Focus(FocusState.Keyboard);e.Handled=true;
            }
        };
    }
    internal void SetSource(DailyBook book,Weather w,bool reset){
        var old=first;
        var prev=data;
        data=new(book);
        PlaceName=w.City.Name;
        IsCached=w.IsCached;
        if(reset) {index=0;dialog?.Hide();}
        else if(prev!=null && first!=default)index=Math.Clamp((old.Year-data.Start.Year)*12+old.Month-data.Start.Month,0,11);
        first=data.Start.AddMonths(index);
        if(!loaded)return;
        if(layout<0)Adapt();
        else if(prev!=null && prev.Start==data.Start && !reset)RefreshDays();
        else Render();
    }
    internal void Configure(bool isLight,bool f,HighContrastPalette? high,double textScale)
    {
        if((light,fahrenheit,palette,scale)==(isLight,f,high,textScale))return;
        light=isLight;fahrenheit=f;palette=high;scale=textScale;
        layout=-1;if(loaded)Adapt();
    }
    internal void ReportStatus(string status,string? action=null)
    {
        Credit.Text=status;
        LoadClimate.Visibility=Show(action!=null);
        LoadClimate.Content=action;
    }
    void Adapt(){
        if(data==null || Root.ActualWidth<10)return;
        double w=Root.ActualWidth/scale;
        int next=w<494?0:w<680?1:w<900?2:w<940?3:4;
        int columns=next>=3?12:w<290?4:6;
        if(layout==next && monthColumns==columns)return;
        monthColumns=columns;
        layout=next;
        Stamp.Visibility=Show(!Tiny);
        ViewTrends.Visibility=Show(TrendRequested!=null);
        ViewTrends.Content=Tiny?"看趋势":"查看该月趋势";
        Months.ColumnSpacing=Tiny?3:Wide?6:4;
        CalendarPanel.Padding=Wide?new(14,0,14,1):Tiny?new(3,0,3,2):new(9,0,9,1);
        Overview.Padding=Narrow?new(12,10,12,14):new(16,12,16,20);
        Render();
    }
    void Render(){
        if(data==null)return;
        Overview.Background=CalendarPanel.Background=Surface;
        Week.Height=(Wide?46:38)*Math.Min(scale,1.55);
        Week.Children.Clear();
        for(int i=0;i<7;i++){
            var day=Label("周"+"一二三四五六日"[i],Tiny?12:14,true,Muted);
            if(Wide)day.Margin=new(3,0,0,0);
            else day.HorizontalAlignment=HorizontalAlignment.Center;
            At(Week,day,i);
        }
        Months.ColumnDefinitions.Clear();Months.RowDefinitions.Clear();
        int columns=monthColumns;
        for(int i=0;i<columns;i++)Months.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        for(int i=0;i<12/columns;i++)Months.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto,MinHeight=(Wide?50:42)*Math.Min(scale,1.65)});
        // Keep the native buttons attached across breakpoints and theme changes.
        for(int i=0;i<12;i++){
            if(i<tabs.Count){
                Grid.SetColumn(tabs[i],i%columns);Grid.SetRow(tabs[i],i/columns);
                continue;
            }
            var b=SurfaceButton();int id=i;
            b.Click+=(_,_)=>Select(id);
            b.KeyDown+=(_,e)=>{
                int dx=e.Key switch{VirtualKey.Left=>-1,VirtualKey.Right=>1,VirtualKey.Up=>-monthColumns,VirtualKey.Down=>monthColumns,_=>0};
                if(dx!=0&&id+dx is >=0 and <12){Select(id+dx);tabs[index].Focus(FocusState.Keyboard);e.Handled=true;}
            };
            At(Months,b,i%columns,i/columns);tabs.Add(b);
        }
        Select(index);
    }
    internal void Select(int number){
        if(data==null || number<0 || number>11 || tabs.Count!=12)return;
        index=number;first=data.Start.AddMonths(number);
        for(int i=0;i<12;i++){
            var date=data.Start.AddMonths(i);
            bool active=number==i;
            var text=active?palette?.SelectedText??Ink(0x151817):Muted;
            var panel=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            if(date.Month==1)panel.Children.Add(Label(date.Year.ToString(),10,false,text));
            var title=Label(MonthNames[date.Month-1],Tiny?12:14,true,text);
            title.HorizontalAlignment=HorizontalAlignment.Center;panel.Children.Add(title);
            tabs[i].Content=new Border{Background=active?palette?.Selection??Ink(0xFFD450):Surface,
                BorderThickness=new(1),CornerRadius=new(7),BorderBrush=palette?.Text??(active?Ink(0xFFE393):Ink(light?0xADBED4:0x676F8A)),Child=panel};
            Describe(tabs[i],$"{date.Year}年{date.Month}月"+(active?"，已选择":""));
            tabs[i].IsTabStop=active;
            AutomationProperties.SetItemStatus(tabs[i],active?"已选择":"");
        }
        RefreshDays();
    }
    void RefreshDays(){
        var dates=CalendarData.DisplayDates(first);
        int focusIndex=cells.FindIndex(b=>b.FocusState==FocusState.Keyboard);
        DateOnly? prior=focusIndex>=0?(DateOnly?)cells[focusIndex].Tag:null;
        bool reuse=cells.Count==dates.Length && cells.Count>0 && Equals(cells[0].Tag,dates[0]);
        if(!reuse){cells.Clear();Board.Children.Clear();}
        Board.RowDefinitions.Clear();
        for(int i=0;i<dates.Length/7;i++){
            Board.RowDefinitions.Add(new RowDefinition{Height=new GridLength((Wide?101:Tiny?96:94)*Math.Min(scale,1.7))});
            var line=reuse?(Border)Board.Children[i]:new Border{Height=1,VerticalAlignment=VerticalAlignment.Top};
            line.Background=contrast?Fore:Ink(light?0x526894:0x111C37,light?(byte)24:(byte)84);
            if(!reuse){Grid.SetColumnSpan(line,7);At(Board,line,0,i);}
        }
        int focusAt=Array.IndexOf(dates,prior.HasValue&&prior.Value.Month==first.Month?prior.Value:index==0?data.CapturedDay:first);
        for(int i=0;i<dates.Length;i++){
            var d=data.Get(dates[i]); int id=i;
            bool other=d.Date.Month!=first.Month;
            bool available=!other;
            var b=reuse?cells[i]:SurfaceButton();b.Margin=Wide?new(2,7,2,4):new(1,4,1,3);
            b.Opacity=other&&!contrast?(light?.42:.27):1;
            b.Tag=d.Date;
            b.Content=DayTile(d);
            b.IsEnabled=available;
            b.IsTabStop=i==focusAt;
            b.IsHitTestVisible=available;
            Describe(b,Description(d));
            if(reuse)continue;
            b.Click+=async (_,_)=>{
                if(b.Tag is DateOnly date && date.Month==first.Month)await OpenDay(data.Get(date),b);
            };
            b.KeyDown+=(_,e)=>{
                int dx=e.Key switch{VirtualKey.Left=>-1,VirtualKey.Right=>1,VirtualKey.Up=>-7,VirtualKey.Down=>7,_=>0};
                if(dx==0)return;
                int target=id+dx;
                if(target>=0&&target<cells.Count&&cells[target].IsHitTestVisible){
                    foreach(var item in cells)item.IsTabStop=false;
                    cells[target].IsTabStop=true;cells[target].Focus(FocusState.Keyboard);
                }
                e.Handled=true;
            };
            At(Board,b,i%7,i/7);cells.Add(b);
        }
        Totals=Summary.From(data.Month(first));
        Stamp.Text=$"{first.Year} 年 {first.Month} 月";
        RenderSummary(Totals);
        if(!reuse && prior.HasValue && focusAt>=0 && dialog==null)cells[focusAt].Focus(FocusState.Keyboard);
    }
}
