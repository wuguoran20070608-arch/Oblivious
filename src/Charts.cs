using Microsoft.UI;
using Microsoft.UI.Text;
using Windows.System;
using Windows.UI.ViewManagement;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;
using static Oblivious.WeatherViewModel;
using ShapePath = Microsoft.UI.Xaml.Shapes.Path;

namespace Oblivious;

public sealed partial class MainWindow
{
    private bool Dark => Root.ActualTheme == ElementTheme.Dark;
    private static Color Tint(int rgb, byte alpha = 255) => Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    private static SolidColorBrush Ink(int rgb, byte alpha = 255) => new(Tint(rgb, alpha));
    private SolidColorBrush NormalInk => Contrast?new SolidColorBrush(_ui.UIElementColor(UIElementType.WindowText)):Ink(Dark?0xF3F6FA:0x162536);
    private SolidColorBrush NormalBackground=>Contrast?new SolidColorBrush(_ui.UIElementColor(UIElementType.Window)):Ink(Dark?0x253342:0xFFFFFF);
    private SolidColorBrush SelectedFill=>Contrast?Ink(0,0):Dark?Ink(0x4497CD,54):Ink(0x1583DD,25);
    private SolidColorBrush Muted => Contrast?NormalInk:Dark ? Ink(0xBFCCD9) : Ink(0x556474);
    private SolidColorBrush Subtle => Dark ? Ink(0xDFEBFA, 20) : Ink(0x183A62, 12);
    private SolidColorBrush Divider => Contrast?NormalInk:Dark ? Ink(0xDAE8FF, 29) : Ink(0x1F4461, 24);
    private SolidColorBrush Accent => Contrast?NormalInk:Dark ? Ink(0x74CEFF) : Ink(0x006DB1);
    private static LinearGradientBrush Gradient(Color from, Color to, bool vertical = false) =>
        new() { StartPoint = new Point(0,0), EndPoint = vertical ? new Point(0,1) : new Point(1,0),
            GradientStops = { new GradientStop { Color=from, Offset=0 }, new GradientStop { Color=to, Offset=1 } } };
    private static void At(Grid host, FrameworkElement control, int column, int row = 0)
    {
        Grid.SetColumn(control,column);
        Grid.SetRow(control,row);
        host.Children.Add(control);
    }
    private static void Plot(Canvas canvas, FrameworkElement item, double left, double top)
    {
        Canvas.SetLeft(item, left);
        Canvas.SetTop(item, top);
        canvas.Children.Add(item);
    }
    private static void Columns(Grid grid, params double[] widths)
    {
        grid.ColumnDefinitions.Clear();
        foreach (double width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width < 0 ?
                new GridLength(-width, GridUnitType.Star) : new GridLength(width) });
    }
    private static Image SkyIcon(int code, bool day, double size) =>
        new() { Source=Picture("Weather/" + Icon(code,day)), Height=size, Width=size, VerticalAlignment=VerticalAlignment.Center };
    private static Ellipse Circle(double size, Brush fill, Brush? stroke=null, double thickness=0) =>
        new() { Width=size, Height=size, Stroke=stroke, StrokeThickness=thickness, Fill=fill };
    private static void AddLine(Canvas c, double x1,double y1,double x2,double y2,Brush brush,double thickness=1)
    {
        c.Children.Add(new Line { X1=x1,Y1=y1,X2=x2,Y2=y2,Stroke=brush,StrokeThickness=thickness,
            StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round });
    }
    private static ShapePath Stroke(PathGeometry geo,Brush color,double width) => new() {
        Data=geo, Stroke=color, StrokeThickness=width, StrokeStartLineCap=PenLineCap.Round,
        StrokeEndLineCap=PenLineCap.Round, StrokeLineJoin=PenLineJoin.Round };
    private static (PathGeometry,PathFigure) BeginPath(Point point)
    {
        var fig=new PathFigure {StartPoint=point};
        return (new PathGeometry {Figures={fig}},fig);
    }

    private readonly List<HourTile> _hourPool=[];
    private readonly Button[] _days=new Button[7];
    private int _selectedHour,_lastFocusedHour;
    private sealed class HourTile
    {
        internal readonly Button Button=ButtonFor("小时预报");
        internal readonly Grid Panel=new(){CornerRadius=new CornerRadius(7)};
        internal readonly TextBlock When=Text("",13,true,HorizontalAlignment.Center);
        internal readonly Image Sky=new(){Height=30,Width=30,VerticalAlignment=VerticalAlignment.Top};
        internal readonly TextBlock Value=Text("",16,true,HorizontalAlignment.Center);
        internal readonly TextBlock Other=Text("",12,false,HorizontalAlignment.Center);
        internal string IconKey="";
        internal int Index;
        internal HourTile()
        {
            Button.Height=double.NaN;
            Button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            Button.VerticalContentAlignment=VerticalAlignment.Stretch;
            Button.VerticalAlignment=VerticalAlignment.Stretch;
            Button.Padding=new Thickness(0);
            Button.BorderThickness=new Thickness(0);
            Button.FocusVisualMargin=new Thickness(1);
            Button.CornerRadius=new CornerRadius(7);
            Button.UseSystemFocusVisuals=true;
            When.VerticalAlignment=Value.VerticalAlignment=VerticalAlignment.Top;
            Other.VerticalAlignment=VerticalAlignment.Bottom;
            Panel.Children.Add(When);Panel.Children.Add(Sky);Panel.Children.Add(Value);Panel.Children.Add(Other);
            Button.Content=Panel;
        }
    }

    private void DrawTabs(bool animate=false)
    {
        string[] names=["气温","降水","风速"];
        if(Tabs.Children.Count==0)
        {
            for(int i=0;i<names.Length;i++)
            {
                int id=i;
                var b=ButtonFor(names[id]);
                b.Content=Text(names[id],13,false,HorizontalAlignment.Center);
                b.Click+=(_,_)=>SelectMetric(id);
                b.KeyDown+=(_,ev)=>
                {
                    int next=ev.Key switch {VirtualKey.Left=>(id+2)%3,VirtualKey.Right=>(id+1)%3,_=>-1};
                    if(next<0)return;
                    ev.Handled=true;
                    SelectMetric(next);((Button)Tabs.Children[next]).Focus(FocusState.Keyboard);
                };
                Tabs.Children.Add(b);
            }
        }
        double buttonWidth=Math.Ceiling(46+27*(TextScale-1));
        for(int i=0;i<names.Length;i++)
        {
            var b=(Button)Tabs.Children[i];
            b.Width=buttonWidth;b.Height=30+19*(TextScale-1);
            b.IsTabStop=i==_mode;
            var label=(TextBlock)b.Content;
            label.FontWeight=i==_mode?FontWeights.SemiBold:FontWeights.Normal;
            label.Foreground=i==_mode?Accent:NormalInk;
            AutomationProperties.SetItemStatus(b,i==_mode?"已选择":"未选择");
            AutomationProperties.SetName(b,names[i]+(i==_mode?"，已选择":""));
        }
        TabUnderline.Background=Accent;
        ShowMetricLine((float)((buttonWidth-TabUnderline.Width)/2+_mode*(buttonWidth+Tabs.Spacing)),animate);
    }

    private void SelectMetric(int id)
    {
        if(_closed || id==_mode)return;
        _mode=id;
        DrawTabs(true);
        DrawHours();
    }

    private int Slots => Math.Clamp((int)(HourPlot.ActualWidth/(68+50*(TextScale-1))),3,12);
    private void ChangePeriod(int direction)
    {
        if(_vm.Report==null)return;
        int place=Math.Clamp(_selectedHour-_offset,0,Slots-1);
        _offset=direction>0? Math.Min(HourCount-Slots,((_offset/Slots)+1)*Slots):
            Math.Max(0,((_offset-1)/Slots)*Slots);
        _selectedHour=Math.Min(HourCount-1,_offset+place);
        DrawHours();
        ReadingFeedback();
    }
    private void SelectHour(int index,bool focus)
    {
        if(_vm.Report==null || _closed)return;
        int old=_selectedHour;_selectedHour=Math.Clamp(index,0,HourCount-1);
        if(_selectedHour<_offset || _selectedHour>=_offset+Slots)
        {
            _offset=Math.Min(HourCount-Slots,(_selectedHour/Slots)*Slots);
            DrawHours();
        }
        else UpdateReading();
        if(focus && _hourPool.Count>_selectedHour-_offset) _hourPool[_selectedHour-_offset].Button.Focus(FocusState.Keyboard);
        if(_selectedHour!=old)ReadingFeedback();
    }
    private bool HandleHourKey(VirtualKey key,int index)
    {
        int goal=key switch
        {
            VirtualKey.Left=>index-1,VirtualKey.Right=>index+1,
            VirtualKey.Home=>0,VirtualKey.End=>HourCount-1,
            VirtualKey.PageUp=>index-Slots,VirtualKey.PageDown=>index+Slots,
            VirtualKey.Enter or VirtualKey.Space=>index,
            _=>int.MinValue
        };
        if(goal==int.MinValue)return false;
        SelectHour(goal,true);return true;
    }

    private HourTile TileAt(int i)
    {
        if(_hourPool.Count<=i)
        {
            var entry=new HourTile();
            entry.Button.Click+=(_,_)=>SelectHour(entry.Index,false);
            entry.Button.KeyDown+=(_,ev)=>ev.Handled=HandleHourKey(ev.Key,entry.Index);
            entry.Button.GotFocus+=(_,_)=>_lastFocusedHour=entry.Index;
            _hourPool.Add(entry);
        }
        var tile=_hourPool[i];
        if(tile.Button.Parent==null)At(TimeCells,tile.Button,i);
        return tile;
    }

    private void UpdateReading()
    {
        if(_vm.Report is not {} w || _selectedHour>=w.Hours.Length || TimeCells.Children.Count==0)return;
        var h=w.Hours[_selectedHour];
        for(int i=0;i<TimeCells.Children.Count;i++)
        {
            var tile=_hourPool[i];bool active=tile.Index==_selectedHour;
            bool now=!w.IsCached && tile.Index==0;
            tile.Button.IsTabStop=active;
            AutomationProperties.SetItemStatus(tile.Button,active?"已选时段":"");
            tile.Panel.Background=active ? SelectedFill:Ink(0,0);
            tile.Panel.BorderBrush=active && Contrast?NormalInk:null;
            tile.Panel.BorderThickness=new Thickness(active && Contrast?2:0);
            tile.When.Foreground=active || now || (tile.When.Text.Contains("明天")||tile.When.Text.Contains("后天")) ? Accent:Muted;
            tile.When.FontWeight=active||now?FontWeights.SemiBold:FontWeights.Normal;
        }
        string wind=double.IsFinite(h.WindSpeed)?$"{h.WindSpeed:0.#} km/h":"暂无";
        string time=$"{w.DateTag(h.Time)} {h.Time:HH:mm}".TrimStart();
        string detail=$"{time}   {Describe(h.Code)}  {_vm.Degree(h.Temperature)}{_vm.Unit[^1]}      降水概率  {h.RainChance}%      风速  {wind}";
        bool compact=HourPlot.ActualWidth/TextScale<428;
        FocusReading.Text=compact?$"{time}   {Describe(h.Code)}  {_vm.Degree(h.Temperature)}{_vm.Unit[^1]}\n降水 {h.RainChance}%     风速 {wind}":detail;
        FocusReading.TextWrapping=compact?TextWrapping.Wrap:TextWrapping.NoWrap;
        AutomationProperties.SetName(FocusReading,detail);
        ToolTipService.SetToolTip(FocusReading,detail);
        DetailMark.Background=Accent;
    }

    private void DrawHours()
    {
        double width=HourPlot.ActualWidth,height=HourPlot.ActualHeight;
        if(_vm.Report is not {} w || width<80 || height<110 || _closed)return;
        int count=Slots;
        double text=TextScale;
        bool shortTitle=width/text<479;
        HoursTitle.Text=shortTitle?"逐小时":"逐小时预报";
        bool split=width<335+191*(text-1);
        Grid.SetRow(TabArea,split?1:0);
        Grid.SetColumn(TabArea,split?0:1);
        Grid.SetColumnSpan(TabArea,split?3:1);
        TabArea.HorizontalAlignment=split?HorizontalAlignment.Left:HorizontalAlignment.Right;
        BackHour.Visibility=Show(_returnToHour!=null);
        ChartLegend.Visibility=Show(!split && width/text>((_mode==2?525:460)+(_returnToHour==null?0:38)));
        ChartLegend.Text=_mode switch {0=>"下方为降水概率",1=>"下方为气温",_=>"km/h  ·  下方为气温"};
        bool compact=width/text<428;
        double bottomSpace=compact?Math.Ceiling(47*text):Math.Ceiling(31*text);
        var inset=new Thickness(-4,4,-4,bottomSpace);
        if(HourPlot.Margin!=inset)HourPlot.Margin=inset;
        double needed=223+bottomSpace+Math.Ceiling((text-1)*114)+(split?Math.Ceiling(32*text):0);
        if(Math.Abs(HourlyCard.Height-needed)>.1)HourlyCard.Height=needed;
        _selectedHour=Math.Clamp(_selectedHour,0,HourCount-1);
        _offset=Math.Clamp(_offset,0,HourCount-count);
        if(_selectedHour<_offset)_offset=_selectedHour;
        if(_selectedHour>=_offset+count)_offset=_selectedHour-count+1;
        Prev.IsEnabled=_offset>0;Next.IsEnabled=_offset+count<HourCount;
        var slice=w.Hours.AsSpan(_offset,count);
        Span<double> values=stackalloc double[count];
        double peak=double.NegativeInfinity,bottom=double.PositiveInfinity;
        for(int i=0;i<count;i++)
        {
            var h=slice[i];
            values[i]=_mode switch {1=>h.RainChance,2=>h.WindSpeed,_=>h.Temperature};
            if(double.IsFinite(values[i])) {peak=Math.Max(peak,values[i]);bottom=Math.Min(bottom,values[i]);}
        }
        if(_mode==1){peak=100;bottom=0;}
        else if(_mode==2){peak=Math.Max(peak,5);bottom=0;}
        else if(peak-bottom<3){var mid=(peak+bottom)/2;peak=mid+1.5;bottom=mid-1.5;}
        bool restoreFocus=_hourPool.Any(x=>x.Button.FocusState==FocusState.Keyboard);
        while(TimeCells.Children.Count>count)TimeCells.Children.RemoveAt(TimeCells.Children.Count-1);
        while(TimeCells.ColumnDefinitions.Count>count)TimeCells.ColumnDefinitions.RemoveAt(TimeCells.ColumnDefinitions.Count-1);
        while(TimeCells.ColumnDefinitions.Count<count)TimeCells.ColumnDefinitions.Add(new ColumnDefinition());
        Curve.Children.Clear();
        double step=width/count;
        int color=_mode switch {1=>Dark?0x94B6FF:0x496FDD,2=>Dark?0x6BDFC7:0x058479,_=>Dark?0x68C6FF:0x1080CF};
        var ink=Contrast?NormalInk:Ink(color);
        double minY=91+54*(text-1),maxY=Math.Max(minY+4,height-31*text);
        var dots=new Point[count];
        for(int i=0;i<count;i++)
            dots[i]=new Point(step*(i+.5),double.IsFinite(values[i])?maxY-(values[i]-bottom)/(peak-bottom)*(maxY-minY):(minY+maxY)*.5);
        // Missing samples create a true gap. Do not interpolate across it or replace it with zero.
        int start=0;
        while(start<count)
        {
            if(!double.IsFinite(values[start])){start++;continue;}
            int end=start;
            while(end+1<count && double.IsFinite(values[end+1]))end++;
            if(end>start)
            {
                var (area,under)=BeginPath(dots[start]);var (line,over)=BeginPath(dots[start]);
                for(int j=start+1;j<=end;j++)
                {
                    var a=dots[j-1];var b=dots[j];
                    BezierSegment Segment()=>new(){Point1=new Point(a.X+step*.4,a.Y),Point2=new Point(b.X-step*.4,b.Y),Point3=b};
                    over.Segments.Add(Segment());under.Segments.Add(Segment());
                }
                under.Segments.Add(new LineSegment{Point=new Point(dots[end].X,height-20*text)});
                under.Segments.Add(new LineSegment{Point=new Point(dots[start].X,height-20*text)});
                under.IsClosed=true;
                if(!Contrast)Curve.Children.Add(new ShapePath{Data=area,Fill=Gradient(Tint(color,54),Tint(color,0),true)});
                Curve.Children.Add(Stroke(line,ink,Contrast?3:2.15));
            }
            start=end+1;
        }
        for(int i=0;i<count;i++)
        {
            var h=slice[i];int id=_offset+i;var tile=TileAt(i); tile.Index=id;
            bool now=id==0 && !w.IsCached;
            bool nextDate=h.Time.Date>w.Time.Date && (i==0 || h.Time.Date!=slice[i-1].Time.Date);
            tile.When.Text=now?"现在":nextDate?$"{w.DateTag(h.Time)} {h.Time:HH}时":$"{h.Time:HH:mm}";
            tile.When.FontSize=nextDate?12:13;
            var icon=Icon(h.Code,h.IsDay);
            if(tile.IconKey!=icon){tile.IconKey=icon;tile.Sky.Source=Picture("Weather/"+icon);}
            tile.Sky.Margin=new Thickness(0,23*text,0,0);
            tile.Value.Text=_mode switch {1=>$"{h.RainChance}%",2=>double.IsFinite(h.WindSpeed)?$"{h.WindSpeed:0.#}":"—",_=>_vm.Degree(h.Temperature)};
            tile.Value.Margin=new Thickness(0,dots[i].Y-30*text,0,0);
            tile.Other.Text=_mode switch {0=>width/text<461?$"降水 {h.RainChance}%":$"{h.RainChance}%",1=>_vm.Degree(h.Temperature),_=>width/text>=525?_vm.Degree(h.Temperature):"km/h"};
            tile.Other.Foreground=_mode==0 && h.RainChance>0?Accent:Muted;
            string wind=double.IsFinite(h.WindSpeed)?$"{h.WindSpeed:0.#} km/h":"暂无";
            string detail=$"{h.Time:M月d日 HH:mm}  {Describe(h.Code)}  {_vm.Degree(h.Temperature)}{_vm.Unit[^1]}\n降水概率 {h.RainChance}%  ·  风速 {wind}";
            ToolTipService.SetToolTip(tile.Button,detail);
            AutomationProperties.SetName(tile.Button,detail.Replace("\n","  "));
            if(double.IsFinite(values[i]))Plot(Curve,Circle(8,now?ink:NormalBackground,ink,2),dots[i].X-4,dots[i].Y-4);
        }
        UpdateReading();
        if(restoreFocus && _lastFocusedHour!=_selectedHour)_hourPool[_selectedHour-_offset].Button.Focus(FocusState.Keyboard);
    }

    private void DrawWeek()
    {
        if (_vm.Report is not {} w || Week.ActualWidth<180 || _closed) return;
        while(Week.RowDefinitions.Count<7)Week.RowDefinitions.Add(new RowDefinition());
        double min=w.Days.Min(d=>d.Low), max=w.Days.Max(d=>d.High);
        double span=Math.Max(max-min,.5);
        bool compact = Week.ActualWidth < 360;
        for(int i=0;i<7;i++)
        {
            var day=w.Days[i];
            int dayId=i;
            string dow = w.IsCached ? Weekday(day.Date) : i switch {0=>"今天",1=>"明天", _=>Weekday(day.Date)};
            var row = new Grid {ColumnSpacing=compact?4:7,Background=Ink(0,0)};
            var zoom=TextScale;
            double width=Week.ActualWidth;
            bool full=width>=283*zoom;
            Columns(row,(compact?37:43)*zoom,full?30:0,full?(compact?49:60)*zoom:Math.Min(width*.26,64*zoom),39*zoom,35*zoom,-1,35*zoom);
            At(row,Text(dow,14,i==0),0);
            if(full)At(row,SkyIcon(day.Code,true,26),1);
            At(row,Text(Describe(day.Code),13),2);
            var chance=Text($"{day.RainChance}%",12,false,HorizontalAlignment.Center);
            chance.Foreground=day.RainChance>0?Accent:Muted;
            At(row,chance,3);
            var low=Text(_vm.Degree(day.Low),14,false,HorizontalAlignment.Right);
            low.Foreground=Muted;
            At(row,low,4);
            var track=new Grid { VerticalAlignment=VerticalAlignment.Center,Height=6,CornerRadius=new CornerRadius(3),Background=Divider };
            Columns(track,-Math.Max(.0001,day.Low-min),-Math.Max(.04*span,day.High-day.Low),-Math.Max(.0001,max-day.High));
            var bar=new Border { CornerRadius=new CornerRadius(3),
                Background=Gradient(Tint(0x5CBFE8),Tint(0xF9AC54)) };
            ((LinearGradientBrush)bar.Background).GradientStops.Insert(1,new GradientStop{Color=Tint(0x8DCEB3),Offset=.42});
            if(Contrast){track.Background=NormalBackground;bar.Background=NormalInk;}
            At(track,bar,1);
            At(row,track,5);
            At(row,Text(_vm.Degree(day.High),14,true),6);
            if (i>0) {var rule=new Border { Height=1,Background=Divider,VerticalAlignment=VerticalAlignment.Top };
                Grid.SetColumnSpan(rule,7);row.Children.Add(rule);}
            string details=$"{day.Date:yyyy年M月d日}  {Weekday(day.Date)}   {Describe(day.Code)}\n最高降水概率 {day.RainChance}%    日出 {SunTime(day.Sunrise)}   日落 {SunTime(day.Sunset)}";
            if(_days[i]==null)
            {
                var button=ButtonFor("");
                _days[i]=button;
                button.Click+=(_,_)=>{if(_vm.Report is {} active)OpenDay(button,active.Days[dayId]);};
                At(Week,button,0,i);
            }
            var control=_days[i];
            AutomationProperties.SetName(control,$"{details}  最低 {_vm.Degree(day.Low)} 最高 {_vm.Degree(day.High)}");
            control.Height=double.NaN;
            control.VerticalAlignment=VerticalAlignment.Stretch;
            control.VerticalContentAlignment=VerticalAlignment.Stretch;
            control.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            control.Padding=new Thickness(0);
            control.BorderThickness=new Thickness(0);
            control.Content=row;
            ToolTipService.SetToolTip(control,details);

        }
    }
    private readonly Flyout _dayPopup=new();
    private void OpenDay(Button owner,Oblivious.Core.Day day)
    {
        _dayPopup.Content=DayPanel(day);
        _dayPopup.ShowAt(owner);
    }

    private StackPanel DayPanel(Oblivious.Core.Day day)
    {
        var details=new StackPanel { Spacing=9, Width=244, RequestedTheme=Root.RequestedTheme };
        details.Children.Add(Text($"{day.Date:yyyy年M月d日}  {Weekday(day.Date)}",16,true));
        var state=new StackPanel { Orientation=Orientation.Horizontal, Spacing=10 };
        state.Children.Add(SkyIcon(day.Code,true,32));
        state.Children.Add(Text($"{Describe(day.Code)}   {_vm.Degree(day.Low)} – {_vm.Degree(day.High)}{_vm.Unit[^1]}",15));
        details.Children.Add(state);
        details.Children.Add(Text($"最高降水概率  {day.RainChance}%"));
        details.Children.Add(Text($"日出  {SunTime(day.Sunrise)}     日落  {SunTime(day.Sunset)}"));
        if(_vm.Report is {} w && w.MorningIndex>=0 && day.Date==w.Hours[w.MorningIndex].Time.Date)
        {
            var morning=w.Hours[w.MorningIndex];
            string time=$"{w.DateTag(morning.Time)} {morning.Time:HH:mm}";
            var jump=ButtonFor("查看"+time+"的风速",38);
            jump.Content="查看"+time+"的风速";
            jump.Background=SelectedFill;
            ToolTipService.SetToolTip(jump,"查看风速 (Ctrl+M)，按 Esc 返回");
            jump.Click+=(_,_)=>{
                _dayPopup.Hide();
                DispatcherQueue.TryEnqueue(()=>GoToMorning(_days[1]));
            };
            details.Children.Add(jump);
        }
        return details;
    }

    private static string SunTime(DateTime? time) => time?.ToString("HH:mm") ?? "--:--";
}
