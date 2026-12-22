#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Oblivious.Core;
using Windows.Foundation;
using System.Net.Http;
using static Oblivious.Core.WeatherService;

namespace Oblivious;
public sealed partial class MainWindow
{
    private async Task Integrated34(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _vm.Prefs.AutoRefresh=false;Theme34(true);
        string[] expected=["当前天气","每小时预报","未来七天","天气详细信息","天气地图","月度天气","天气概况","月度天气趋势","天气信息","每日摘要"];
        Ensure34(_sections.Count==10 && NavNames.SequenceEqual(expected),"registered ten targets");
        Ensure34(_navItems.Select((b,i)=>AutomationProperties.GetName(b).StartsWith(expected[i])).All(v=>v),"all navigation labels accessible");
        Ensure34(!Search.IsSuggestionListOpen && _searchOpenEvents==0 && _vm.Report?.City.Name=="武汉","no startup suggestions");
        if(App.OpenHourly){
            for(int i=0;i<15&&_navIndex!=1;i++)await Task.Delay(120);
            Ensure34(_navIndex==1,"startup --hourly");
        }else Ensure34(_navIndex==0,"default startup");
        Probe.Write($"DPI scale {Root.XamlRoot.RasterizationScale}, client {Root.ActualWidth} x {Root.ActualHeight}, entry --hourly={App.OpenHourly}");
        await Size34(resize,1328,822);
        await Route34(0);
        await shot("01-home",Root);
        OpenWeatherNav(true,true);await Task.Delay(340);
        Ensure34(_navOpen && _navItems.All(b=>b.IsLoaded && b.ActualHeight>=40) && _navKeyboard,"keyboard menu and ten tap targets");
        await shot("02-open",Root);
        Ensure34(EscapeView()&&!_navOpen,"menu Escape");
        await Task.Delay(300);
        await Route34(1,true);await shot("03-hourly",Root);
        Ensure34(_metric==ForecastMetric.Overview && _timeline.Today==_dayIndex && Slots==24,"hourly overview");
        await Route34(2);await shot("04-week",Root);
        await Route34(3,true);
        for(int i=0;i<200&&(!_airStarted||_airBusy);i++)await Task.Delay(100);
        Ensure34(_tiles.Count==12 && _detailCols==4 && _tiles[0].Label.Text=="温度" && _tiles[5].Label.Text=="湿度","12 ordered tiles");
        Ensure34(_tiles[0].Button.FocusState!=FocusState.Unfocused,"keyboard focus on temperature");
        await shot("05-details",Root);
        double anchor=Scroller.VerticalOffset;
        await Press34(_tiles[0].Button,680);
        Ensure34(_navIndex==1 && _dayIndex==_timeline.Today && _selectedHour==_timeline.Current,"open current from temperature");
        SelectDate(_timeline.Today+1);
        await Task.Delay(320);
        Ensure34(_dayIndex==_timeline.Today+1,"choose next day");
        Probe.Write($"before return offset {Scroller.VerticalOffset}, expected {anchor}, stored {_returnToHour?.Scroll}, route {_navIndex}");
        Ensure34(EscapeView(),"return from hourly");
        for(int i=0;i<5;i++){
            await Task.Delay(90);
            Probe.Write($"restore +{(i+1)*90} ms offset {Scroller.VerticalOffset}, destination {NavOffset(3)}, route {_navIndex} focus {_tiles[0].Button.FocusState}");
        }
        Ensure34(Math.Abs(Scroller.VerticalOffset-anchor)<3 && _navIndex==3 && _tiles[0].Button.FocusState!=FocusState.Unfocused,"origin and focus restored");
        await Route34(5,true);
        for(int i=0;i<600&&(!_historyStarted||_historyBusy);i++)await Task.Delay(100);
        Ensure34(_daily!=null && _daily.HasClimate && Monthly.Selection==_daily.Start,"climate and calendar");
        await shot("06-calendar",Root);
        int next=13-_daily!.Start.Month;
        if(next>11)next=11;
        Monthly.Select(next);await Task.Delay(350);
        var chosen=Monthly.Selection;
        Ensure34(chosen==_daily.Start.AddMonths(next),"month index across year "+chosen);
        await Route34(6,true);await shot("07-overview",Root);
        Ensure34(Monthly.Selection==chosen && Trends.SelectedYear==0,"overview selection stays independent");
        await Route34(5);
        await Press34(Monthly.TrendButton,860);
        Ensure34(Trends.SelectedYear==chosen.Year && Trends.SelectedMonth==chosen.Month && _navIndex==7,"transfer month and navigate");
        await Route34(7,true);
        Trends.SelectPeriod(2026,6);await Task.Delay(390);
        await shot("08-trend",Root);
        var stats=Trends.TestStats;
        Ensure34(stats.Length==4 && Math.Round(stats[2].Average??-1,2)==5.52,"four rows match historic source");
        await Route34(8,true);
        Ensure34(Trends.InfoTarget.FocusState!=FocusState.Unfocused,"weather information focused");
        await Route34(9,true);
        Ensure34(Trends.SummaryTarget.FocusState!=FocusState.Unfocused && _navIndex==9,"daily summary focused and pinned");
        await shot("09-tables",Root);
        await Route34(4);
        await WaitAtlas34();
        var map=WeatherMap;
        await shot("10-map",Root);
        map.TestSelect(2);await Task.Delay(350);
        _vm.Prefs.Quality=MotionQuality.Still;LayoutAtlas();await Task.Delay(380);
        Ensure34(!map.Running,"static wind when motion off");
        _vm.Prefs.Quality=MotionQuality.Standard;LayoutAtlas();
        map.TestSelect(7);await Task.Delay(270);
        int calls=_feeds.HttpRequests;
        _vm.Prefs.Fahrenheit=true;WeatherText();DrawHours();DrawWeek();DrawDetails();LayoutExtensions();
        await Task.Delay(520);
        Ensure34(calls==_feeds.HttpRequests && map.TestRead.Contains("°F") && _vm.Unit=="°F" && Monthly.Selection==chosen && Trends.SelectedMonth==6,"unit changes preserve picks, no requests");
        _vm.Prefs.Fahrenheit=false;WeatherText();DrawHours();DrawWeek();DrawDetails();LayoutExtensions();
        await Press34(map.TestPlay,980);
        Ensure34(map.Running,"playback started");
        var old=_vm.Report!.City;
        var slow=LoadCityAsync(Popular[2]);
        await Task.Delay(20);
        var latest=LoadCityAsync(old);
        await Task.WhenAll(slow,latest);
        await Task.Delay(480);
        Ensure34(_vm.Report.City.Id==old.Id && !_loading && (_daily?.Today==DateOnly.FromDateTime(_vm.Report.Time)) && (map.Region==null||map.Region.Region.City.Id==old.Id),"A-B-A late request blocked");
        var request1=LoadCityAsync(old);
        var request2=LoadCityAsync(old);
        await Task.WhenAll(request1,request2);
        Ensure34(_vm.Report.City.Id==old.Id && !_loading && _weatherRequest==null,"overlapping F5");
        var network=_vm.Data;
        _vm.Data=new WeatherService(Path.Combine(Probe.Dir,"Cache"),new HttpClient(new OfflineLink()));
        await LoadCityAsync(old);
        Ensure34(_vm.Report.IsCached && _vm.Report.City.Id==old.Id && !Search.IsSuggestionListOpen,"offline city fallback");
        _vm.Data=network;
        await LoadCityAsync(old);await Task.Delay(450);
        Ensure34(!_vm.Report.IsCached && _vm.Report.City.Id==old.Id,"recovered online");
        await Route34(0);
        foreach(int w in new[]{799,800,801}){
            await Size34(resize,w,715);
            Ensure34(_navSmall==(w<800) && (SmallNav.Visibility==Visibility.Visible)==_navSmall,"nav breakpoint "+w);
            OpenWeatherNav(true,true);await Task.Delay(330);
            Ensure34(_navOpen && NavSurface.ActualHeight<=Body.ActualHeight && !Search.IsSuggestionListOpen,"pane "+w);
            await shot("break-"+w,Root);
            CloseWeatherNav(false);await Task.Delay(160);
        }
        Contrast=true;Probe.DisableAnimation=true;Repaint();Layout();
        await Route34(3,true);await shot("contrast-detail",Root);
        Ensure34(!InteractiveMotion && Contrast && _tiles.All(c=>!string.IsNullOrEmpty(AutomationProperties.GetName(c.Button))),"contrast path and reduced motion");
        await Route34(7);await shot("contrast-trend",Root);
        Contrast=HighContrastActive();Probe.DisableAnimation=false;Theme34(false);Layout();
        await Route34(0);
        Ensure34(_searchOpenEvents==0,"no unintended search openings through all modules");
        BeginSearch();await Task.Delay(250);
        Ensure34(Search.IsSuggestionListOpen && Search.ItemsSource is City[] {Length:>0},"explicit search opens");
        Choose(Popular[2]);
        for(int i=0;i<300&&_loading;i++)await Task.Delay(100);
        await Task.Delay(380);
        Ensure34(_vm.Report.City.Name=="上海" && !_loading && !Search.IsSuggestionListOpen && _searchOpenEvents==1,"explicit change city");
        await shot("11-shanghai",Root);
        _vm.ToggleStar();SaveSettings();
        var prior=new WeatherViewModel(Probe.Dir);
        Ensure34(prior.Favorite && prior.Target.Id==Popular[2].Id && !prior.Prefs.Fahrenheit,"preferences and favorites survive reload");
        Probe.Write($"PASS {_checks34} end-to-end assertions, entry --hourly={App.OpenHourly}");
    }
}
#endif
