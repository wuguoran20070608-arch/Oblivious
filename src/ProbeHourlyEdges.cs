#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Media;
using Oblivious.Core;
using Windows.Foundation;
using Windows.System;
using Metric=Oblivious.Core.ForecastMetric;

namespace Oblivious;
public sealed partial class MainWindow
{
    private async Task CheckForecastEdges(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _vm.Prefs.AutoRefresh=false;
        var live=_vm.Report!;
        int checks=0;
        void Test(bool ok,string name)
        {
            Probe.Write((ok?"OK ":"FAIL ")+name);
            if(!ok) throw new InvalidOperationException(name);
            checks++;
        }
        double Offset() => HourlyCard.TransformToVisual(Scroller).TransformPoint(new Point()).Y;
        async Task Run(Button b)
        {
            ((IInvokeProvider)new ButtonAutomationPeer(b).GetPattern(PatternInterface.Invoke)).Invoke();
            await Task.Delay(260);
        }
        resize(1040,800);
        Root.RequestedTheme=ElementTheme.Dark;Root.Background=Ink(0x19222B);
        await Task.Delay(310);
        RevealForecastPanel(true);await Task.Delay(310);
        Test(Offset() is >=-2 and <=15,"direct launch into hourly panel");
        await shot("open-hourly",null);
        bool Hit(int i)
        {
            Point point=HourPlot.TransformToVisual(Root).TransformPoint(new Point(_axis.Center(i),_graphTop+22));
            return VisualTreeHelper.FindElementsInHostCoordinates(point,Root).Contains(_hourPool[i].Button);
        }
        Test(Enumerable.Range(0,Slots).All(Hit),"actual XAML hit test at all 24 hourly centres");
        Test(_hourPool.Take(Slots).All(t=>AutomationProperties.GetName(t.Button).Contains("气温") &&
            AutomationProperties.GetSizeOfSet(t.Button)==24 && !string.IsNullOrWhiteSpace(AutomationProperties.GetName(t.Button))),
            "accessible names, positions and set sizes");
        Test(_hourPool.Take(Slots).Count(t=>t.Button.IsTabStop)==1 &&
            AutomationProperties.GetName(GraphItem)=="图表" && AutomationProperties.GetName(ListItem)=="列表",
            "single hourly tab stop and view selector accessible names");
        var first=DateCards.Children[0] as Button;
        Test(AutomationProperties.GetName(first!).Contains("历史模型数据"),"yesterday explicitly described as model history");
        SelectMetric((int)Metric.Humidity);
        CompareSwitch.IsOn=false;
        SelectDate(_timeline.Today+1);
        SelectHour(_offset+16,true);
        long instant=_timeline.Samples[_selectedHour].Instant;
        var handle=_hourPool[SelectedColumn].Button;
        double previous=Scroller.VerticalOffset;
        Test(Root.KeyboardAccelerators.Any(x=>x.Key==VirtualKey.F5),"F5 bound on window");
        RefreshNow();
        for(int i=0;i<125 && _loading;i++)await Task.Delay(125);
        await Task.Delay(350);
        Test(!_loading && _vm.Report!.IsCached==false && _vm.Report.FetchedAt>=live.FetchedAt,"live refresh completed");
        Test(_timeline.Samples[_selectedHour].Instant==instant && _metric==Metric.Humidity && !Comparing &&
            _pinned && !_rolling && ReferenceEquals(handle,_hourPool[SelectedColumn].Button),"refresh preserves instant, metric, comparison and button");
        Test(Math.Abs(Scroller.VerticalOffset-previous)<12,"same-city refresh keeps vertical scroll");
        SetHourView(true);await Task.Delay(350);
        await Run(ExpandHours);
        string fields=AutomationProperties.GetName(_hourPool[SelectedColumn].Button);
        Test(new[]{"体感","降水","风速","风向","云量","可见度","阵风","湿度","露点","气压","紫外线"}.All(fields.Contains),"expanded list accessible fields");
        var scrollBefore=HourScroller.HorizontalOffset;
        Apply(_vm.Report!);await Task.Delay(350);
        Test(_expandedList && _list && Math.Abs(HourScroller.HorizontalOffset-scrollBefore)<2 && _timeline.Samples[_selectedHour].Instant==instant,
            "same-city refresh keeps expanded list and horizontal offset");
        await Run(ExpandHours);SetHourView(false);
        var rain=WinterExample(live,true);Apply(rain);ToCurrent();SelectMetric(1);SetRainRange(true);SelectQuarter(7,true);
        long quarter=_timeline.ShortRain[7].Instant;
        var later=_timeline.ShortRain.Skip(1).Append(_timeline.ShortRain[^1] with {
            Instant=_timeline.ShortRain[^1].Instant+900,Time=_timeline.ShortRain[^1].Time.AddMinutes(15)}).ToArray();
        var updated=rain with {Time=rain.Time.AddMinutes(15),Timeline=new ForecastTimeline(_timeline.Samples,_timeline.Current,_timeline.Dates.Select(d=>d.Daily).ToArray(),later)};
        Apply(updated);
        Test(_shortRain && _quarterIndex==6 && _timeline.ShortRain[SelectedColumn].Instant==quarter,"refresh retains chosen 15-minute instant");
        SetHourView(true);
        Probe.Write($"selected quarter {quarter} entered list {_timeline.Samples[_selectedHour].Instant} col={SelectedColumn} {FocusReading.Text}");
        await Task.Delay(310);
        Probe.Write($"list settled {_timeline.Samples[_selectedHour].Instant} col={SelectedColumn} {FocusReading.Text}");
        Test(_timeline.Samples[_selectedHour].Instant==quarter && FocusReading.Text.Contains("水量"),"quarter maps to hour and list reports water");
        SetHourView(false);ToCurrent();SelectMetric(0);
        SelectHour(_offset+7,true);
        Test(FocusReading.Text.Contains("16:00") && FocusReading.Text.Contains("42%"),"16:00 at an unlabelled hour");
        Test(EscapeView() && !_pinned && !HourDetail.Children.OfType<Border>().Any(c=>c.Child is StackPanel),"Escape closes pinned data");
        SelectHour(_offset,true);await shot("left-tip",HourlyCard);
        SelectHour(_offset+Slots-1,true);await shot("right-tip",HourlyCard);
        Test(HourDetail.Children.OfType<Border>().All(v=>Canvas.GetLeft(v)>=0 && Canvas.GetLeft(v)+v.ActualWidth<=HourPlot.ActualWidth+1),"edge cursor stays in plot");
        _hasFocus=true;SyncPrecipitationMotion();await Task.Delay(520);
        Test(!InteractiveMotion || _falls.Count>0,"visible rain resumes");
        resize(820,500);await Task.Delay(280);
        Scroller.ChangeView(null,Scroller.ScrollableHeight,null,true);await Task.Delay(320);
        Test(_falls.Count==0,"leaving viewport stops precipitation particles");
        _hasFocus=false;
        resize(1040,800);await Task.Delay(290);
        SelectMetric(2);SelectDate(0);await Task.Delay(270);
        Test(!Prev.IsEnabled && _offset==0,"first date bounded");
        SelectDate(_timeline.Dates.Length-1);await Task.Delay(290);
        Test(!Next.IsEnabled && Range.Limit==HourCount,"last date bounded");
        var better=live with{City=WeatherService.Popular.First(c=>c.Id!=live.City.Id)};
        GoToMorning();Apply(better);await Task.Delay(450);
        Test(_returnToHour==null && _rolling && _selectedHour==_timeline.Current && _dayIndex==_timeline.Today,
            "change of city resets timeline and shortcut history");
        Apply(live);ToCurrent();SelectMetric(0);
        var old=live with {Timeline=null,Hours=live.Hours.Take(24).ToArray(),IsCached=true};
        Apply(old);ToCurrent();SelectMetric(1);
        Test(!RainFour.IsEnabled && !_shortRain && DateCards.Children.Count<=2,"old cache disables fine forecast");
        Apply(live);ToCurrent();SelectMetric(0);await Task.Delay(440);
        Test(_atmosphere.DrawErrors==0 && !_loading,"renderer healthy after refresh and missing data");
        Probe.Write($"PASS hourly edges {checks} assertions");
    }
}
#endif
