#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using Windows.Foundation;
using Windows.System;
using Windows.Graphics.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Metric = Oblivious.Core.ForecastMetric;

namespace Oblivious;

public sealed partial class MainWindow
{
    // Deliberately confined to the verification build. Unlabelled hours are deterministic fixtures.
    private static Weather WinterExample(Weather live, bool rain=false)
    {
        DateTime start=new(2026,12,20);
        long Epoch(DateTime t)=>new DateTimeOffset(t,TimeSpan.FromHours(8)).ToUnixTimeSeconds();
        int[] high=[5,6,8,10,7,8,12,5,6,7,8], low=[-2,-1,4,5,3,-2,4,-2,0,2,1];
        int[] codes=[0,0,1,2,80,1,3,61,71,95,0];
        double[] temp=[-2,-1,0,1.3,3,5,6,6,6,5,4,3,2,2,2,2,1,1,0,0,0,0,0,-1];
        double[] amounts=[0,.1,.8,0,.6,1.2,.7,.9,1.8,1.6,.3,.3,.9,0,0,0,0,0,0,0,0,.2,.15,0];
        var days=Enumerable.Range(0,11).Select(k=>{
            var d=start.AddDays(k);
            var rise=d.AddHours(7).AddMinutes(13);
            var sunset=d.AddHours(17).AddMinutes(25);
            return new Day(d,high[k],low[k],codes[k],rain?96:k==1?1:0,rise,sunset)
                { SunriseInstant=Epoch(rise),SunsetInstant=Epoch(sunset),TotalMm=rain?amounts.Sum():0 };
        }).ToArray();
        int current=rain ? 35 : 34;
        var samples=Enumerable.Range(0,264).Select(k=>{
            var t=start.AddHours(k);
            int p=k-32, j=(p+48)%24;
            double v=p>=0 && p<24?temp[p]:low[k/24]+(high[k/24]-low[k/24])*(.5+.5*Math.Cos((t.Hour-15)*Math.PI/12));
            if (rain && p==8) v=4;
            bool day=t.Hour is >=8 and <18;
            int code=p>=0 && p<24?p==0||p>19?1:0:codes[k/24];
            double a=rain?amounts[j]:0;
            bool snow=j is 2 or 10 or 11 or 12;
            double liquid=snow?a*.35:a, depth=snow?a*.45:0;
            return new Hour(t,v,a>0?snow?71:61:code,day,rain?j==8?42:a>0?80:0:p is >=4 and <=5?1:0,4+j%9)
            {
                Instant=Epoch(t),Apparent=v-2-(j%4)*.3,Humidity=65+16*Math.Sin(j*.5),
                Cloud=Math.Min(100,(j%10)*11),Precipitation=a,Rain=liquid,Snowfall=depth,WindFrom=(j*33)%360,
                Gust=12+(j%10)*1.9,VisibilityKm=22+12*Math.Cos(j*.42),DewPoint=v-6,
                Pressure=1012+7*Math.Sin(j*.31),Uv=day?Math.Max(0,11.5-Math.Abs(t.Hour-13)*2.3):0
            };
        }).ToArray();
        var quarters=Enumerable.Range(1,16).Select(i=>{
            var t=start.AddHours(current).AddMinutes(i*15);double a=rain?amounts[i]/4:0;
            return new QuarterHour(Epoch(t),t,a,a,0);
        }).ToArray();
        var w=samples[current];
        return live with {Time=w.Time,Temperature=w.Temperature,FeelsLike=w.Apparent,Code=w.Code,IsDay=true,
            IsCached=false, Hours=samples[current..(current+48)],Days=days[1..8],
            Timeline=new ForecastTimeline(samples,current,days,quarters)};
    }

    private async Task ExerciseHourly(string suite,Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        if (suite=="edge33") { await CheckForecastEdges(shot,resize); return; }
        var live=_vm.Report!;
        _vm.Prefs.AutoRefresh=false;
        int checks=0;
        void Check(bool value,string name)
        {
            Probe.Write((value?"OK ":"FAIL ")+name);
            if (!value) throw new InvalidOperationException(name);
            checks++;
        }
        double X(FrameworkElement el,FrameworkElement parent) => el.TransformToVisual(parent).TransformPoint(new Point()).X;
        double Y(FrameworkElement el,FrameworkElement parent) => el.TransformToVisual(parent).TransformPoint(new Point()).Y;
        async Task Press(Button b)
        {
            if (!b.IsLoaded || !b.IsEnabled || b.Visibility!=Visibility.Visible) throw new InvalidOperationException("Cannot press "+b.Name);
            ((IInvokeProvider)new ButtonAutomationPeer(b).GetPattern(PatternInterface.Invoke)).Invoke();
            await Task.Delay(200);
        }
        async Task View(bool list)
        {
            var target=list?ListItem:GraphItem;
            var peer=FrameworkElementAutomationPeer.CreatePeerForElement(target);
            if(peer?.GetPattern(PatternInterface.SelectionItem) is ISelectionItemProvider item) item.Select();
            else ViewSelector.SelectedItem=target;
            await Task.Delay(290);
            Check(_list==list && ViewSelector.SelectedItem==target,"SelectorBar selection "+(list?"list":"graph"));
        }
        async Task AtWidth(int windowWidth,int target=0)
        {
            Root.Width=double.NaN;
            resize(windowWidth,800);await Task.Delay(360);
            if (Root.ActualWidth<windowWidth-2)
            {
                // Win32 caps larger hidden windows to the monitor. Stretch the actual XAML root for layout testing.
                Probe.Write($"window capped to {Root.ActualWidth}, requesting layout width {windowWidth}");
                Root.Width=windowWidth;await Task.Delay(300);
            }
            if (target>0 && Math.Abs(PanelWidth-target)>1)
            {
                resize((int)Math.Round(Root.ActualWidth+target-PanelWidth),800);await Task.Delay(330);
            }
            if (target>0) {
                Check(Math.Abs(PanelWidth-target)<=1,"true panel width "+target);
                var (expectedW,expectedH)=target switch{620=>(590,281),940=>(906,349),1260=>(1230,394),_=>(0,0)};
                if (expectedW>0)Check(Math.Abs(HourPlot.ActualWidth-expectedW)<=2 && Math.Abs(HourPlot.ActualHeight-expectedH)<=2,
                    $"unchanged graph {target} = {HourPlot.ActualWidth} x {HourPlot.ActualHeight}");
            }
            double y=Y(HourlyCard,Scroller);
            Scroller.ChangeView(null,Math.Max(0,Scroller.VerticalOffset+y-9),null,true);
            await Task.Delay(160);
            Probe.Write($"layout window={Root.ActualWidth} body={PanelWidth} days={DatesInView} left={_chartLeft} plot={HourPlot.ActualWidth}x{HourPlot.ActualHeight} labels={_axis.Labels().Count()} tabH={HourlyHeader.ActualHeight} headerY={Y(DateLane,HourlyHeader)} panelY={Y(HourPanel,HourlyHeader)} graphY={Y(HourPlot,HourlyHeader)} bodyBottom={Y(HourPanel,HourlyHeader)+HourPanel.ActualHeight} theme={Root.ActualTheme}");
        }
        void Geometry()
        {
            Check(HourlyCard.ActualWidth<=Scroller.ActualWidth+1 && X(ViewTrack,HourlyHeader)+ViewTrack.ActualWidth<=PanelWidth+2 &&
                X(ChartActions,HourPanel)+ChartActions.ActualWidth <= PanelWidth+2 &&
                X(Next,HourlyCard)+Next.ActualWidth<=HourlyCard.ActualWidth+2 &&
                DateCards.ActualWidth<=PanelWidth+2 && !double.IsNaN(HourPlot.ActualWidth) && TimeCells.Children.Count==Slots,
                $"width fits {PanelWidth} text={TextScale} metric={_metric}");
            if (!_list)
                Check(_hourPool.Take(Slots).Select((cell,i)=>Math.Abs(X(cell.Button,HourPlot)-_axis.Edge(i))).Max()<=2,
                    "native hourly hit boundaries match chart");
        }
        async Task Raster(string name,double scale)
        {
            var rt=new RenderTargetBitmap();
            double factor=scale/Root.XamlRoot.RasterizationScale;
            await rt.RenderAsync(HourlyCard,(int)Math.Round(HourlyCard.ActualWidth*factor),(int)Math.Round(HourlyCard.ActualHeight*factor));
            using var fs=File.Create(Path.Combine(Probe.Dir,name+".png"));
            using var stream=fs.AsRandomAccessStream();
            var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,(uint)rt.PixelWidth,(uint)rt.PixelHeight,
                96,96,(await rt.GetPixelsAsync()).ToArray());
            await encoder.FlushAsync();
            Check(Math.Abs(rt.PixelWidth-HourlyCard.ActualWidth*scale)<3,"render " + name + $" {rt.PixelWidth}x{rt.PixelHeight} real desktop scale {Root.XamlRoot.RasterizationScale}");
        }
        Check(live.Days.Length==7 && live.Hours[0]==_timeline.Samples[_timeline.Current] && _timeline.Samples.Length>=240 &&
            _timeline.Dates.Length>=10 && _timeline.Today>0,"real weather extended timeline and original dashboard projections");
        await shot("home-live-light",HourlyCard);
        Root.RequestedTheme=ElementTheme.Dark;Root.Background=Ink(0x19222B);
        await Task.Delay(210);
        await shot("home-dark",null);
        await AtWidth(1040,940);
        await shot("live-dark",HourlyCard);
        Check(_axis.Labels().Count()==12 && Slots==24 && _axis.Stride==2 && DatesInView==6 && Tabs.Visibility==Visibility.Visible,
            "940 native 12 labels 24 hours 6 days 9 pills");
        Geometry();
        var sunny=WinterExample(live);
        Apply(sunny);ToCurrent();await Task.Delay(320);
        await shot("reference-dark",HourlyCard);
        await Raster("reference-200",2);
        var a=(Button)DateCards.Children[0];var b=(Button)DateCards.Children[1];
        Probe.Write($"reference {a.ActualWidth}x{a.ActualHeight} {b.ActualWidth}x{b.ActualHeight} title={HoursTitle.ActualHeight} {PlotHeader.ActualHeight} toggle={CompareSwitch.ActualHeight} selector={ViewTrack.ActualWidth}x{ViewTrack.ActualHeight}");
        Check(_values[0]==-2 && _values[2]==0 && _values[6]==6 && _values[8]==6 && _axis.Labels().Contains(16) &&
            Curve.Children.OfType<TextBlock>().Any(t=>t.Text=="22日周二") &&
            Curve.Children.OfType<StackPanel>().SelectMany(s=>s.Children.OfType<TextBlock>()).Any(t=>t.Text=="17:25"),"reference temperatures, midnight and exact sunset");
        Check(Curve.Children.OfType<Image>().Any(im=>im.Source is Microsoft.Graphics.Canvas.UI.Xaml.CanvasImageSource),
            "Win2D temperature gradient active");
        if (suite=="size33")
        {
            await AtWidth(676,620);await shot("size620",HourlyCard);Geometry();
            await AtWidth(1360,1260);await shot("size1260",HourlyCard);Geometry();
            await AtWidth(492);await shot("size492",HourlyCard);Geometry();
            Probe.Write($"PASS hourly size {checks}");return;
        }
        Check(Math.Abs(a.ActualWidth-140)<=2 && Math.Abs(b.ActualWidth-189)<=2 && Math.Abs(b.ActualHeight-120)<=1 &&
            Math.Abs(Y(DateLane,HourlyHeader)-56)<=2 && Math.Abs(Y(HourPanel,HourlyHeader)-188)<=2 &&
            Math.Abs(Y(HourPlot,HourlyHeader)-236)<=2 && Math.Abs(HourPlot.ActualWidth-906)<=2 && Math.Abs(HourPlot.ActualHeight-349)<=2,
            "940 main reference edges within 2 DIP");
        await Raster("reference-100",1);await Raster("reference-150",1.5);
        await Press((Button)DateCards.Children[2]);
        Check(_timeline.Dates[_dayIndex].Date.Day==22 && _timeline.Samples[_offset].Time.Hour==0 && !_rolling,"tomorrow natural day starts at midnight");
        await shot("selected-next",HourlyCard);
        await Press(Prev);
        Check(_dayIndex==_timeline.Today && _timeline.Samples[_offset].Time.Hour==0 && !_rolling,"previous natural day");
        await Press(Recenter);
        Check(_rolling && _selectedHour==_timeline.Current && _timeline.Samples[_offset].Time.Hour==8,"back to rolling current hour");
        CompareSwitch.IsOn=true;await Task.Delay(220);
        Check(_metric==Metric.Overview && _extraValues[8]==_timeline.Samples[_offset+8].Apparent && _values[8]==6,"overlay only changes comparison line");
        await shot("comparison",HourlyCard);
        CompareSwitch.IsOn=false;await Task.Delay(210);
        await Press(DatesNext);Check(_firstDate>0 && _rolling,"dates rail scroll independent of time selection");
        await Press(DatesPrev);Check(_firstDate==0,"dates rail earlier");
        await Press((Button)Tabs.Children[8]);
        Check(_metric==Metric.Apparent && _values[8]==_timeline.Samples[_offset+8].Apparent && _extraValues[8]==6,"temperature and apparent reverse cleanly");
        await Press((Button)Tabs.Children[0]);
        var mixed=WinterExample(live,true);
        Apply(mixed);ToCurrent();
        _hasFocus=true;SyncPrecipitationMotion();await Task.Delay(530);
        Check(!InteractiveMotion || _falls.Count>0,"precipitation particles when focused and visible");
        _hasFocus=false;SyncPrecipitationMotion();
        Check(_falls.Count==0,"precipitation suspended in background");
        Check(!_axis.Labels().Contains(7) && _timeline.Samples[_offset+6].Time.Hour==15 &&
            _timeline.Samples[_offset+8].Time.Hour==17,"16:00 lies between the 15:00 and 17:00 ticks");
        HoverHour(_hourPool[7]);
        var hover=Reading(7);
        Check(hover.Contains("16:00") && hover.Contains("42%") && HourDetail.Children.OfType<Border>().Any(),"hover at 16:00");
        await shot("hover-16",HourlyCard);
        await Press(_hourPool[7].Button);
        Check(SelectedColumn==7 && _pinned && FocusReading.Text==hover,"tap activation and hover have the same value");
        HandleHourKey(VirtualKey.Left,_selectedHour);
        Check(SelectedColumn==6 && FocusReading.Text.Contains("15:00"),"hour between two graph labels");
        HandleHourKey(VirtualKey.Right,_selectedHour);
        Check(FocusReading.Text==hover,"keyboard and hover have the same value");
        await shot("keyboard-16",HourlyCard);
        await View(true);await Task.Delay(160);
        Check(_cardsInView==6 && SelectedColumn==7 && FocusReading.Text.Contains("16:00") && FocusReading.Text.Contains("42%") &&
            _hourPool[7].Panel.Children.OfType<StackPanel>().Any(sp=>sp.Children.OfType<TextBlock>().Any(t=>t.Text=="4°")),
            "list tracks graph time, temperature and chance");
        await shot("list-brief",HourlyCard);
        await Press(ExpandHours);
        Check(_expandedList && FocusReading.Text.Contains("紫外线") && FocusReading.Text.Contains("露点") &&
            FocusReading.Text.Contains("阵风"),"expanded list adds fields");
        await shot("list-full",HourlyCard);
        double scroll=HourScroller.HorizontalOffset;
        Check(GoToMorning(ExpandHours),"Ctrl+M from expanded list");
        await Task.Delay(260);
        Check(!_list && _metric==Metric.Wind && _timeline.Samples[_selectedHour].Time.Hour==8,"wind at 08:00 from list");
        Check(EscapeView(),"Esc returns from morning");
        await Task.Delay(300);
        Check(_list && _expandedList && SelectedColumn==7 && Math.Abs(HourScroller.HorizontalOffset-scroll)<2,
            $"expanded state, time and offset restored {HourScroller.HorizontalOffset}/{scroll}");
        await Press(ExpandHours);await View(false);
        Check(_metric==Metric.Overview && FocusReading.Text==hover,"graph restores identical reading");
        ToCurrent();
        foreach (var m in Enum.GetValues<Metric>())
        {
            ((Button)Tabs.Children[(int)m]).Focus(FocusState.Programmatic);
            await Press((Button)Tabs.Children[(int)m]);
            Check(_metric==m && PlotTitle.Text==Metrics[(int)m] && _values[8]==ForecastTimeline.Value(_timeline.Samples[_offset+8],m),
                "bound native metric " + m);
            Geometry();
            await shot($"chart-{(int)m}-{m}",HourlyCard);
            if (m==Metric.Precipitation)
            {
                Check(RainFour.IsEnabled && _extraValues.Length==24 && Math.Abs(_extraValues[^1]-mixed.Timeline!.Samples.Skip(_offset).Take(24).Sum(h=>h.Precipitation))<.001,"rain cumulative axis");
                await Press(RainFour);
                Check(_shortRain && Slots==16 && _values[1]==_timeline.ShortRain[1].Amount*4 && _extraValues[^1]==_timeline.ShortRain.Sum(q=>q.Amount) && ChartNote.Text.Contains("插值"),
                    "four hours, quarter-hour water and intensity");
                await shot("rain-four",HourlyCard);
                await Press(_hourPool[15].Button);
                Check(_quarterIndex==15 && FocusReading.Text.Contains("15 分钟"),"last quarter selected");
                Check(GoToMorning() && RestoreHour() && _shortRain && _quarterIndex==15,"short-rain bookmark");
                CompareSwitch.IsOn=false;
                Check(_extraValues.Length==0 && !RightAxis,"rain comparison hidden");
                CompareSwitch.IsOn=true;await Press(RainFull);
                Check(!_shortRain && Slots==24,"back to 24 hours");
            }
        }
        Scroller.Focus(FocusState.Programmatic); SelectMetric(0);ToCurrent();Apply(sunny);ToCurrent();
        await AtWidth(676,620);await shot("size620",HourlyCard);Geometry();
        Check(DatesInView==5 && _axis.Labels().Count()==6 && MetricPicker.Visibility==Visibility.Visible,"620 compact");
        await AtWidth(1360,1260);await shot("size1260",HourlyCard);Geometry();
        Check(DatesInView==7 && _axis.Labels().Count()==12 && HourPlot.ActualHeight==394,"1260 wide");
        foreach(int width in new[]{492,800,1180,1472})
        {
            await AtWidth(width);Geometry();
            Check(Math.Abs(Root.ActualWidth-width)<2,"target logical width "+width);
            await shot($"window-{width}",HourlyCard);
            if(width!=492)continue;
            SelectMetric(1);await Task.Delay(250);Geometry();await shot("narrow-rain",HourlyCard);
            SelectMetric(0);await View(true);await Press(ExpandHours);
            await shot("narrow-list",HourlyCard);await Press(ExpandHours);await View(false);
        }
        _vm.Prefs.Fahrenheit=true;SelectMetric(3);Repaint();
        Check(FocusReading.Text.Contains("°F") && FocusReading.Text.Contains("露点"),"Fahrenheit and dew point");
        await shot("fahrenheit",HourlyCard);
        _vm.Prefs.Fahrenheit=false;
        Root.RequestedTheme=ElementTheme.Light;Root.Background=Ink(0xEDF2F8);
        SelectMetric(0);ToCurrent();
        await AtWidth(1040,940);await shot("reference-light",HourlyCard);
        Contrast=true;Repaint();await shot("contrast",HourlyCard);
        Check(_hourPool[SelectedColumn].Panel.BorderThickness.Left==2 && !InteractiveMotion,"contrast branch");
        Contrast=HighContrastActive();
        Probe.DisableAnimation=true;MotionChanged(_ui,new object());await Task.Delay(200);
        Check(!InteractiveMotion && _falls.Count==0 && HourPanel.Opacity==1,"animation opt-out");
        Probe.DisableAnimation=false;MotionChanged(_ui,new object());
        _testScale=1.5; Layout();Repaint();await AtWidth(800);Geometry();await shot("text150",HourlyCard);
        _testScale=2; Layout();Repaint();await AtWidth(492);Geometry();await shot("text200",HourlyCard);
        SelectMetric(1);await Task.Delay(250);Geometry();await shot("text200-rain",HourlyCard);
        _testScale=0;Layout();
        await AtWidth(1180);
        var hours=sunny.Hours.Take(24).Select((h,i)=>h with { RainChance=i<4?-1:0, WindSpeed=i==7||i==8?double.NaN:h.WindSpeed, Gust=double.NaN, Apparent=double.NaN, Precipitation=double.NaN }).ToArray();
        var legacy=sunny with { Timeline=null,Hours=hours,IsCached=true };
        Apply(legacy);ToCurrent();SelectMetric(2);await Task.Delay(300);
        Check(_timeline.Samples.Length==24 && double.IsNaN(_mainY[7]) && !Reading(7).Contains("NaN") &&
            Reading(7).Contains("风速 —") && Reading(7).Contains("12/21"),"partial cached day, missing wind, explicit date");
        await shot("gap",HourlyCard);
        SelectMetric(1);
        Check(!RainFour.IsEnabled && _extraValues.All(double.IsNaN),"no fake short term or total for legacy data");
        SelectMetric(0);await shot("cached",HourlyCard);
        Apply(live);ToCurrent();SelectMetric(1);
        Probe.Write($"live quarters {_timeline.ShortRain.Length} dates {_timeline.Dates.Length} hours {HourCount}");
        if (RainFour.IsEnabled)
        {
            await Press(RainFour);await shot("live-rain-four",HourlyCard);await Press(RainFull);
            Check(_timeline.ShortRain.Length==16,"live 15 min data");
        }
        SelectMetric(0);
        await AtWidth(1180);await shot("live-full",null);
        Scroller.ChangeView(null,Scroller.ScrollableHeight,null,true);await shot("lower",null);
        Check(Week.Children.Count==7 && Forecast.ActualHeight>HourlyCard.ActualHeight && _atmosphere.DrawErrors==0,"weekly cards, live and healthy renderer");
        Probe.Write($"PASS hourly {checks} assertions");
    }
}
#endif
