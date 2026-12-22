#if VERIFY
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Oblivious.Core;
using System.Net.Http;
using Windows.Foundation;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

public sealed partial class MainWindow
{
    private sealed class OfflineLink:HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            =>throw new HttpRequestException("Offline test");
    }
    private async Task Inspect(string which,Func<string,FrameworkElement?,Task> capture,Action<int,int> resize)
    {
        if(which is not ("all" or "widgets" or "motion" or "offline" or "sound")) throw new ArgumentException("Unknown UI suite");
        _vm.Prefs.AutoRefresh=false;
        int n=0;
        void Expect(bool value,string label)
        {
            Probe.Write((value?"OK ":"FAIL ")+label);
            if(!value)throw new InvalidOperationException(label);
            n++;
        }
        async Task Invoke(Button button)
        {
            if (!button.IsEnabled || button.Visibility!=Visibility.Visible) throw new Exception(button.Name+" disabled");
            var peer=new ButtonAutomationPeer(button);
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
            await Task.Delay(160);
        }
        bool Hit(FrameworkElement control)
        {
            var pt=control.TransformToVisual(Root).TransformPoint(new Point(control.ActualWidth/2,control.ActualHeight/2));
            var hit=VisualTreeHelper.FindElementsInHostCoordinates(pt,Root);
            return hit.Contains(control);
        }
        var initial=_vm.Report!;
        var cache=Path.Combine(Probe.Dir,"Cache");
        string cacheFile=Directory.GetFiles(cache,"forecast-v2-"+initial.City.Key+".json").Single();
        var timestamp=File.GetLastWriteTimeUtc(cacheFile);
        if(which is "all" or "widgets")
        {
            Expect(_atmosphere.Ready,"drawing surface");
            Expect(TravelerTarget.Visibility==Visibility.Collapsed && _atmosphere.PresentedOutfit==null &&
                Hit(OutfitButton),"no floating character in Wuhan aerial with clothing information accessible");
            Expect(Hit(Expand) && Hit(DemoStart) && Hit(OutfitButton) && Hit(AudioToggle) && Hit(Refresh),"toolbar hit targets");
            Expect(Hit(Search) && Hit(Locate) && Hit(Cities) && Hit(Settings),"title bar input regions");
            Expect(Week.Children.Count==7 && Week.Children.OfType<Button>().All(c=>c.IsTabStop && AutomationProperties.GetName(c).Contains("年")),"seven focusable daily buttons");
            var day=DayPanel(initial.Days[3]);
            Expect(((TextBlock)day.Children[0]).Text.Contains(initial.Days[3].Date.ToString("yyyy年M月d日")),"date details");
            int page=_timeline.Dates[_dayIndex+1].Range.First;
            await Invoke(Next);Expect(_offset==page,"hour page 2");
            for(int step=0;step<18 && Next.IsEnabled;step++)await Invoke(Next);
            Expect(_offset+Slots==HourCount && !Next.IsEnabled,"hour last page");
            await Invoke(Prev);Expect(_offset+Slots<HourCount,"hour previous page");
            for(int step=0;step<18 && Prev.IsEnabled;step++)await Invoke(Prev);
            Expect(_offset==0 && !Prev.IsEnabled,"hour return");
            await Invoke((Button)Tabs.Children[1]);Expect(_metric==ForecastMetric.Precipitation,"precipitation chart");
            await Invoke((Button)Tabs.Children[2]);Expect(_metric==ForecastMetric.Wind,"wind chart");
            await Invoke((Button)Tabs.Children[0]);Expect(_metric==ForecastMetric.Overview,"temperature chart");
            var late=initial.Time.Date.AddHours(22);
            _vm.Report=initial with{Time=late,Timeline=null,Hours=initial.Hours.Select((v,j)=>v with{Time=late.AddHours(j)}).ToArray()};
            LoadTimeline(_vm.Report,true);DrawHours();
            string Third() => AutomationProperties.GetName(_hourPool[2].Button);
            Expect(Third().Contains("明天") && Third().Contains("00:00") && Curve.Children.OfType<TextBlock>().Any(t=>t.Text.Contains("周") || t.Text.Contains("/")),"midnight date marker");
            await capture("midnight",HourlyCard);
            _vm.Report=initial;LoadTimeline(initial,true);DrawHours();
            await Invoke(DemoStart);
            Expect(Place.Text=="场景演示" && _preview=="day" && EndPreview.Visibility==Visibility.Visible &&
                RealDataTitle.Text.Contains(initial.City.Name) && _vm.Report==initial,"demo split");
            HeatSlider.Value=-5;
            await Task.Delay(490);
            Expect(Today.Text.Contains("羽绒") && _atmosphere.PresentedOutfit==null,"aerial clothing follows current dial");
            _samplePlace=PlaceIndex.All.Single(p=>p.Code=="420111").City;
            AnimateScene();
            for(int i=0;i<50 && _isDecoding;i++)await Task.Delay(40);
            await Task.Delay(510);
            Expect(Hit(TravelerTarget) && TravelerTarget.IsTabStop && TravelerTarget.Flyout==_wardrobe,"clickable character and flyout");
            var image=DisplayedPhoto;
            var t0=_atmosphere.SimTime;
            SpeedSlider.Value=37; DirectionSlider.Value=90; HeatSlider.Value=-5;
            await Task.Delay(1000);
            Expect(_atmosphere.Velocity.X<-8 && _attire.Scarf,"east wind and scarf");
            DirectionSlider.Value=270;
            await Task.Delay(1350);
            Expect(_atmosphere.Velocity.X>8 && _atmosphere.SimTime>t0+1.5 && DisplayedPhoto==image,"same backdrop changes wind continuously");
            DirectionSlider.Value=0; SpeedSlider.Value=0;
            await Task.Delay(1250);
            Expect(_atmosphere.Velocity.Length()<1 && WindReading.Text.Contains("静风"),"calm");
            SkyPicker.SelectedIndex=Array.FindIndex(Scenes,x=>x.Key=="rain");
            Expect(_attire.HasUmbrella && _scene=="rain","interactive rain selection");
            SpeedSlider.Value=55;
            Expect(_attire.Hood && !_attire.HasUmbrella,"raincoat in high winds");
            BuildOutfit();
            Expect(((StackPanel)_wardrobe.Content).Children.OfType<TextBlock>().Any(x=>x.Text.Contains("雨衣")),"outfit explanation");
            double collapsed=Hero.ActualHeight;
            await Invoke(Expand); Expect(_expanded && Hero.ActualHeight>collapsed+100,"expand");
            await Invoke(Expand); await Task.Delay(260); Expect(!_expanded && Math.Abs(Hero.ActualHeight-collapsed)<1,"collapse");
            SetPerson(false);
            Expect(TravelerTarget.Visibility==Visibility.Collapsed && !_vm.Prefs.ShowPerson,"hide character");
            BuildOutfit();
            Expect((string)((Button)((StackPanel)_wardrobe.Content).Children.Last()).Content=="显示旅行者","show from outfit menu");
            SetPerson(true);
            Expect(TravelerTarget.Visibility==Visibility.Visible,"restore character");
            await Invoke(EndPreview);
            Expect(_preview==null && _vm.Report==initial && Place.Text==initial.City.Name &&
                File.GetLastWriteTimeUtc(cacheFile)==timestamp && _conditions==(SceneWeather.Live(initial) with
                { Landscape=PlaceIndex.For(initial.City) }),"exit restores live data and preserves cache");
            _vm.Prefs.Fahrenheit=true; WeatherText();DrawHours();DrawWeek();DrawDetails();
            Expect(Feels.Text.Contains("°F") && Temp.Text==_vm.Degree(initial.Temperature),"Fahrenheit display");
            _vm.Prefs.Fahrenheit=false;WeatherText();
            await Invoke(Star);
            Expect(_vm.Favorite && new WeatherViewModel(Probe.Dir).Favorite,"saved favorite");
            await Invoke(Star);
            Expect(!_vm.Favorite && !new WeatherViewModel(Probe.Dir).Favorite,"remove favorite");
        }
        if(which is "all" or "motion")
        {
            SetPreview("day");
            await Task.Delay(850);
            Probe.DisableAnimation=true;MotionChanged(_ui,new object());
            await Task.Delay(260);
            int stopped=_atmosphere.Frames;
            await Task.Delay(640);
            Expect(!_atmosphere.Running && _atmosphere.Frames==stopped && !Motion,"system motion opt-out branch");
            HeatSlider.Value=-10;DirectionSlider.Value=315;
            Expect(_attire.Layer==Clothing.Parka && _atmosphere.Frames>stopped && !_atmosphere.Running,"still updates on changed data");
            Probe.DisableAnimation=false;MotionChanged(_ui,new object());
            await Task.Delay(420);
            Expect(_atmosphere.Running,"system animation resume");
            _vm.Prefs.Quality=MotionQuality.Light;AnimateScene();SaveSettings();
            Expect(_atmosphere.Running && new WeatherViewModel(Probe.Dir).Prefs.Quality==MotionQuality.Light,"light mode persists");
            _vm.Prefs.Quality=MotionQuality.Still;AnimateScene();
            stopped=_atmosphere.Frames;
            await Task.Delay(440);
            Expect(!_atmosphere.Running && stopped==_atmosphere.Frames,"user animation off");
            _vm.Prefs.Quality=MotionQuality.Standard;AnimateScene();
            resize(500,560);
            await Task.Delay(620);
            Scroller.ChangeView(null,Scroller.ScrollableHeight,null,true);
            await Task.Delay(550);stopped=_atmosphere.Frames;
            await Task.Delay(460);
            Expect(_outOfView && !_atmosphere.Running && stopped==_atmosphere.Frames,"scroll suspend");
            Scroller.ChangeView(null,0,null,true);
            await Task.Delay(600);
            Expect(!_outOfView && _atmosphere.Running && _atmosphere.Frames>stopped,"scroll resume");
            if(AppWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.Minimize(false);
                await Task.Delay(580);
                stopped=_atmosphere.Frames;
                await Task.Delay(350);
                Expect(_minimized && !_atmosphere.Running && stopped==_atmosphere.Frames,"minimize suspend");
                presenter.Restore(false);
                await Task.Delay(700);
                Expect(!_minimized && _atmosphere.Running && _atmosphere.Frames>stopped,"restore resume");
            }
            SetPreview(null);resize(1180,758);
        }
        if(which is "all" or "offline")
        {
            var online=_vm.Data;
            _vm.Data=new WeatherService(cache,new HttpClient(new OfflineLink()));
            await LoadCityAsync(initial.City);
            Expect(_vm.Report!.IsCached && Updated.Text.Contains("缓存") && Notice.IsOpen,"offline cache labeled");
            await capture("cached",null);
            await LoadCityAsync(Popular[2]);
            Expect(_vm.Report.City==initial.City && _vm.Target==initial.City && Notice.Message.Contains(initial.City.Name),"failed city keeps previous data");
            _vm.Report=null; UpdatePanels();
            _vm.Data=new WeatherService(Path.Combine(Probe.Dir,"no-data"),new HttpClient(new OfflineLink()));
            await LoadCityAsync(initial.City);
            Expect(Retry.Visibility==Visibility.Visible && Empty.Visibility==Visibility.Visible,"cold offline start");
            await Invoke(OfflineDemo);
            await Task.Delay(690);
            Expect(Dashboard.Visibility==Visibility.Visible && Forecast.Visibility==Visibility.Collapsed && _atmosphere.Running,"standalone demo");
            await capture("offline",null);
            await Invoke(EndPreview);
            Expect(Empty.Visibility==Visibility.Visible && !_atmosphere.Running,"standalone exit");
            _vm.Data=online;
            await LoadCityAsync(initial.City);
            Expect(_vm.Report is {IsCached:false} && _atmosphere.Running,"online recovery");
            Expect(_navItems.Count == _sections.Count && NavLinks.Children.Count == _sections.Count &&
                Tabs.Children.Count == Metrics.Length && MetricMenu.Items.Count == Metrics.Length,
                "recovery keeps a single set of weather controls");
        }
        if (which is "all" or "sound")
        {
            Expect(!_vm.Prefs.Ambient && !_ambience.Active && _ambience.Submitted==0,"silent by default");
            // The verification build zeroes all submitted samples after synthesis.
            _hasFocus=true;
            await Invoke(AudioToggle);
            for(int i=0;i<45 && _ambience.Submitted<4;i++) await Task.Delay(60);
            int begin=_ambience.Submitted;
            var clock=System.Diagnostics.Stopwatch.StartNew();
            await Task.Delay(2000);
            double rate=(_ambience.Submitted-begin)/clock.Elapsed.TotalSeconds;
            Probe.Write($"silent WinMM buffers {_ambience.Submitted}, rate {rate:F2}/s, active {_ambience.Active}");
            Expect(_ambience.Active && rate is >44 and <56,"20ms audio buffer pacing after device start");
            _hasFocus=false; UpdateAudio(); await Task.Delay(560);
            Expect(!_ambience.Active && _vm.Prefs.Ambient,"mute on background");
            begin=_ambience.Submitted;
            _hasFocus=true; UpdateAudio();
            for(int i=0;i<45 && _ambience.Submitted<begin+4;i++) await Task.Delay(60);
            Expect(_ambience.Active && _ambience.Submitted>begin+3,"audio resume");
            await Invoke(AudioToggle);await Task.Delay(400);
            Expect(!_ambience.Active && !_vm.Prefs.Ambient,"toggle sound off");
            _hasFocus=false;
        }
        Expect(_atmosphere.Ready && _atmosphere.DrawErrors==0,"healthy renderer");
        Probe.Write($"PASS {n} UI assertions {which}");
    }
}
#endif
