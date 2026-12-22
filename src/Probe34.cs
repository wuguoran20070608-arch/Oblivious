#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Oblivious.Core;
using System.Net.Http;
namespace Oblivious;
public sealed partial class MainWindow
{
    private int _checks34;
    private void Ensure34(bool value,string label)
    {
        Probe.Write((value?"OK ":"FAIL ")+label);
        if(!value)throw new InvalidOperationException(label);
        _checks34++;
    }
    private static async Task Press34(Button b,int ms=270)
    {
        for(int pass=0;pass<30 && (!b.IsLoaded || b.ActualWidth<1);pass++)await Task.Delay(40);
        if(!b.IsLoaded || !b.IsEnabled || b.Visibility!=Visibility.Visible || b.ActualWidth<1)
            throw new InvalidOperationException("Control not available "+b.Name);
        ((IInvokeProvider)new ButtonAutomationPeer(b).GetPattern(PatternInterface.Invoke)).Invoke();
        await Task.Delay(ms);
    }
    private async Task Size34(Action<int,int> resize,int width,int height=820)
    {
        Root.Width=double.NaN; resize(width,height); await Task.Delay(420);
        if(Root.ActualWidth<width-1) {Root.Width=width;await Task.Delay(320);}
        Ensure34(Math.Abs(Root.ActualWidth-width)<=1,$"layout {width}, effective {Root.ActualWidth}");
    }
    private async Task Route34(int section,bool keyboard=false)
    {
        OpenWeatherNav(keyboard,true);await Task.Delay(170);
        Ensure34(_navOpen,"menu opened "+section);
        await Press34(_navItems[section],760);
        Ensure34(!_navOpen && _navIndex==section && !Search.IsSuggestionListOpen,$"route {section} active {_navIndex}, scroll {Scroller.VerticalOffset} of {Scroller.ScrollableHeight}");
    }
    private void Theme34(bool dark)
    {
        Root.RequestedTheme=dark?ElementTheme.Dark:ElementTheme.Light;
        Root.Background=Ink(dark?0x19222B:0xEDF2F8);
        Repaint();
    }
    private async Task CheckTrends34(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _vm.Prefs.AutoRefresh=false; Theme34(true);
        await Size34(resize,1012);
        int trend=_sections.FindIndex(s=>s.Anchor==Trends);
        await Route34(trend);
        for(int i=0;i<460 && (!_historyStarted||_historyBusy);i++)await Task.Delay(100);
        Ensure34(_daily?.HasClimate==true && _historyIssue==null,"annual source and climate");
        await shot("trends",Trends);
        await shot("tables",Trends.FindName("Tables") as FrameworkElement);
        Ensure34(Math.Abs(Trends.ActualWidth-940)<1,"trend reference width 940 DIP");
        Ensure34(Trends.SelectedRange.Rows.All(r=>r.date<_daily!.Today),"no forecast in historical tables");
        Trends.SelectPeriod(2026,6);
        await Task.Delay(440);
        await shot("june-clean",Trends);
        Ensure34(Trends.TestStats[2].Max==37.9 && Math.Round(Trends.TestStats[2].Average!.Value,2)==5.52,"monthly daily precipitation");
        var expected=Trends.TestStats;
        Trends.TestPoint(26);
        await shot("june-temperature",Trends);
        for(int i=1;i<4;i++){
            await Press34(Trends.TestTabs[i]);
            Ensure34(Trends.PlotData.Metric==i && Trends.TestStats.SequenceEqual(expected),"metric "+i+" independent summary");
            Trends.TestPoint(13);
            await shot("june-metric-"+i,Trends);
            if(i==1){
                Trends.TestRain(true,0);
                Ensure34(Math.Round(Trends.PlotData.Dots[^1].Upper!.Value,1)==165.7,"total precipitation");
                await shot("june-accumulated",Trends);
                Trends.SelectPeriod(2024,2);
                Trends.TestRain(true,2);
                Ensure34(Trends.PlotData.Dots.Length==29 && Math.Round(Trends.PlotData.Dots[^1].Upper!.Value,2)==11.97,"leap month snowfall");
                await shot("leap-snow",Trends);
                Trends.SelectPeriod(2026,6);
            }
        }
        await Route34(trend+1,true);
        Ensure34(Trends.InfoTarget.FocusState!=FocusState.Unfocused,"first table key focus");
        await Route34(trend+2,true);
        Ensure34(Trends.SummaryTarget.FocusState!=FocusState.Unfocused,"second table key focus");
        await Route34(trend-2);
        Monthly.Select(1);await Task.Delay(300);
        Ensure34(Trends.SelectedMonth==6 && Trends.SelectedYear==2026,"calendar browse independent");
        await Press34(Monthly.TrendButton,850);
        var target=Monthly.Selection;
        Ensure34(Trends.SelectedYear==target.Year && Trends.SelectedMonth==target.Month && _navIndex==trend,"view month link transfers year and month");
        await Size34(resize,692);Theme34(false);
        Trends.SelectPeriod(2026,6);
        await Press34(Trends.TestTabs[1]);
        await shot("narrow-trends",Trends);
        await Route34(trend+1);await Route34(trend+2);
        await Size34(resize,492,700);
        await shot("small-trends",Trends);
        Ensure34(_searchOpenEvents==0,"trend search events");
        Probe.Write($"PASS {_checks34} trends");
    }

    private async Task CheckHistory34(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _vm.Prefs.AutoRefresh=false; Theme34(true);
        await Size34(resize,1012);
        var calendar=_sections.FindIndex(s=>s.Name=="月度天气");
        await Route34(calendar);
        for(int i=0;i<460 && (!_historyStarted||_historyBusy);i++)await Task.Delay(100);
        Ensure34(_daily!=null && _daily.HasClimate,$"Climate loaded {_daily?.Rows.Count} rows, issue={_historyIssue}");
        Ensure34(_historyIssue==null && _daily!.Rows.Count>365,"online archive and historical overlap");
        var book=_daily!;
        var dt=new CalendarData(book);
        Ensure34(dt.Get(book.Today).High==_timeline.Dates[_timeline.Today].Daily.High,"same daily high in hourly and calendar");
        Ensure34(dt.Get(book.Last.AddDays(1)).Kind==Basis.Climate,"forecast boundary");
        Ensure34(Monthly.CanOpen(book.Today) && !Monthly.CanOpen(book.Last.AddDays(1)),"hourly gating");
        await shot("calendar",Monthly);
        await shot("calendar-940",Monthly.CalAnchor);
        await shot("overview-940",Monthly.OverviewAnchor);
        for(int i=0;i<12;i++){
            Monthly.Select(i); await Task.Delay(75);
            var s=Monthly.CountsForSelection;
            var count=DateTime.DaysInMonth(Monthly.Selection.Year,Monthly.Selection.Month);
            Ensure34(s.Wet+s.Dry+s.Missing==count,"daily coverage "+Monthly.Selection);
            Ensure34(Monthly.DayButtons.Count(b=>b.IsEnabled)==count,"adjacent days disabled");
            Ensure34(Monthly.DayButtons.Count(b=>b.IsTabStop)==1,"roving tab stop");
        }
        Monthly.Select(1);
        await shot("next-month",Monthly);
        await shot("january-940",Monthly.CalAnchor);
        await Route34(calendar+1);
        Ensure34(Monthly.Selection==book.Start.AddMonths(1),"overview keeps selection");
        Monthly.Select(0);
        await Route34(calendar);
        var today=Monthly.DayButtons.First(b=>b.Tag is DateOnly d && d==book.Today);
        await Press34(today,450);
        Ensure34(Monthly.ActiveDialog?.PrimaryButtonText=="查看逐时预报","hourly click available");
        Monthly.ActiveDialog?.Hide();await Task.Delay(380);
        double original=Scroller.VerticalOffset;
        Monthly.Requested!(book.Today,today);
        await Task.Delay(450);
        Ensure34(_dayIndex==_timeline.Today && _metric==ForecastMetric.Overview && RestoreHour(),"returns to date");
        await Task.Delay(390);
        Ensure34(Math.Abs(Scroller.VerticalOffset-original)<3 && today.FocusState!=FocusState.Unfocused,"date focus and exact calendar offset restored");
        Monthly.Select(2);await Size34(resize,492,696);Theme34(false);await shot("narrow-month",Monthly);
        _vm.Prefs.Fahrenheit=true;DrawHours();DrawDetails();LayoutExtensions();
        await Size34(resize,1012);
        await shot("month-light",Monthly);
        Ensure34(Monthly.Selection==book.Start.AddMonths(2),"units and width preserve selection");
        Ensure34(_searchOpenEvents==0,"calendar search events");
        Probe.Write($"PASS {_checks34} monthly checks");
    }

    private async Task CheckDetails34(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _vm.Prefs.AutoRefresh=false;
        Theme34(true);
        await Size34(resize,1180);
        await Route34(3);
        for(int i=0;i<160&&(!_airStarted||_airBusy);i++)await Task.Delay(100);
        Ensure34(_air!=null,$"US AQI {_air?.Value.Index}, timestamp {_air?.Value.Time}");
        Ensure34(_tiles.Count==12 && _tiles.All(t=>t.Image.Source!=null && t.Button.IsTabStop && AutomationProperties.GetName(t.Button).Length>5),"12 accessible live instruments");
        Ensure34(_tiles[0].Label.Text=="温度" && _tiles[5].Label.Text=="湿度","card order");
        var refs=_tiles.ToArray();
        await shot("details",DetailSection);
        await shot("week",WeekCard);
        await shot("details-screen",null);
        for(int i=0;i<_tiles.Count;i++){
            if(TileMetrics[i] is {} metric){
                SelectMetric((int)metric);
                SelectDate(_timeline.Today+1);
                var time=_timeline.Samples[_selectedHour].Instant;
                await Press34(_tiles[i].Button);
                Ensure34(_metric==metric && _selectedHour==_timeline.Current && _dayIndex==_timeline.Today && _returnToHour!=null,"card to current metric "+metric);
                Ensure34(EscapeView() && _timeline.Samples[_selectedHour].Instant==time,"return from card "+i);
                await Task.Delay(190);
            } else{
                await Press34(_tiles[i].Button);
                Ensure34(_dayPopup.IsOpen,"native details "+i);
                _dayPopup.Hide();await Task.Delay(200);
            }
        }
        await Route34(3,true);
        await Press34(_tiles[0].Button,540);
        await Route34(5,true);
        Ensure34(_returnToHour==null && BackHour.Visibility==Visibility.Collapsed,"a different side destination supersedes the old return link");
        await Route34(3,true);
        foreach(var (w,n) in new[]{(492,1),(591,1),(592,2),(648,2),(800,2),(927,2),(928,3),(1012,3),(1180,3),(1251,3),(1252,4),(1332,4),(1472,4)}){
            await Size34(resize,w);
            Ensure34(_detailCols==n && _tiles.All(t=>t.Button.ActualWidth>=255),$"width {Highlights.ActualWidth}, {_detailCols} columns (expect {n})");
            if(w is 648 or 1012 or 1332)await shot("cards-inner-"+Math.Round(Highlights.ActualWidth),DetailSection);
            if(w==1472 || w==492)await shot("cards-"+w,w==492?Root:DetailSection);
        }
        _vm.Prefs.Fahrenheit=true;Theme34(false);await Size34(resize,1040);
        Ensure34(_tiles.SequenceEqual(refs),"tile identity across resizes and theme");
        await shot("light-fahrenheit",DetailSection);
        _feeds=new Feeds(Path.Combine(Probe.Dir,"NoAir"),new HttpClient(new OfflineLink()));
        await LoadAir();
        Ensure34(_air==null && _tiles[7].Grade.Text.Contains("暂无") && _tiles[0].Image.Source!=null,"AQI failure isolated");
        _testScale=2;Layout();await Size34(resize,492,650);
        await shot("large",null);
        Ensure34(_searchOpenEvents==0,"no suggestions through cards");
        Probe.Write($"PASS {_checks34} detail checks");
    }
}
#endif
