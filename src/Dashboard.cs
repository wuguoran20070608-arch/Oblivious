using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using System.Net.Http;
using Windows.System;
using Windows.UI.ViewManagement;
using static Oblivious.Core.WeatherService;
using static Oblivious.WeatherViewModel;
using Window = Microsoft.UI.Xaml.Window;
using Day = Oblivious.Core.Day;

namespace Oblivious;

public sealed partial class MainWindow
{
#if VERIFY
    private readonly WeatherViewModel _vm = new(Probe.Dir);
#else
    private readonly WeatherViewModel _vm = new(App.IsSelfTest
        ? Path.Combine(Environment.CurrentDirectory, $"ObliviousCheck-{Guid.NewGuid():N}")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QingLanWeather2"));
#endif
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(15) };
    private readonly UISettings _ui = new();
    private Atmosphere _atmosphere = null!;
    private CancellationTokenSource? _weatherRequest, _searchRequest;
    private string? _scene, _preview;
    private string _suggested = "";
    private bool _closed, _loading, _minimized, _weatherControlsReady;
    private readonly Flyout _places = new(), _options = new();
    private static readonly (string Key,string Name)[] Scenes = SceneWeather.Menu;
    private static Visibility Show(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
    private bool Motion => Quality != MotionQuality.Still && !_minimized && !_outOfView;
    private bool AnimationAllowed =>
#if VERIFY
        !Probe.DisableAnimation &&
#endif
        _ui.AnimationsEnabled;
    private MotionQuality Quality => AnimationAllowed ? _vm.Prefs.Quality : MotionQuality.Still;
    private static BitmapImage Picture(string file) => new(new Uri("ms-appx:///Assets/" + file + ".png"));

    partial void Setup()
    {
        _atmosphere = new Atmosphere(MotionLayer);
        Root.RequestedTheme = _vm.Prefs.Theme;
        Root.ActualThemeChanged += DashboardThemeChanged;
        Root.SizeChanged += (_, _) =>
        {
            if (_places.IsOpen) _resizingLocation = false;
            Layout();
        };
        SetupExtensions();
        Week.SizeChanged += (_, _) => DrawWeek();
        Highlights.SizeChanged += (_, _) => DrawDetails();
#if VERIFY
        Search.RegisterPropertyChangedCallback(AutoSuggestBox.IsSuggestionListOpenProperty, (_,_)=>{
            if(Search.IsSuggestionListOpen) ++_searchOpenEvents;
            Probe.Write($"suggestions={Search.IsSuggestionListOpen} count={_searchOpenEvents} nav={_navOpen} focus={Search.FocusState}");
        });
#endif
        Search.TextChanged += TypeSearch;
        Search.QuerySubmitted += SubmitSearch;
        // Getting focus is not search intent. A navigation button may be disappearing.
        Search.LostFocus += (_, _) => {
            var session=_searchSession;
            DispatcherQueue.TryEnqueue(() => {
                if(!_closed && _searchSession==session && !SearchFocused()) DismissSearch();
            });
        };
        Search.AddHandler(UIElement.TappedEvent,new TappedEventHandler((_,_)=>{
            if (SearchFocused() && !Search.IsSuggestionListOpen) BeginSearch();
        }),true);
        Search.UpdateTextOnSelect = false;
        SetupPlaces();
        var menuPresenter = MenuStyle("ScrollingMenuPresenter");
        _places.FlyoutPresenterStyle = _options.FlyoutPresenterStyle = _dayPopup.FlyoutPresenterStyle = menuPresenter;
        Settings.Flyout = _options;
        _options.Opening += (_, _) => BuildOptions();
        _options.Content = new StackPanel();
        Refresh.Click += (_, _) => RefreshNow();
        Retry.Click += (_, _) => RefreshNow();
        Star.Click += (_, _) => { _vm.ToggleStar(); SaveSettings(); DrawStar(); };
        Prev.Click += (_, _) => ChangePeriod(-1);
        Next.Click += (_, _) => ChangePeriod(1);
        SetupShowcase();
        SetUpHourNavigation();
        RegisterSections();
        _timer.Tick += (_, _) => { if (_vm.Prefs.AutoRefresh) RefreshNow(automatic: true); };
        _ui.AnimationsEnabledChanged += MotionChanged;
        _ui.TextScaleFactorChanged+=AppearanceChanged;
        _ui.ColorValuesChanged+=AppearanceChanged;
        var refreshKey = new KeyboardAccelerator { Key = VirtualKey.F5 };
        refreshKey.Invoked += (_, e) => { e.Handled = true; RefreshNow(); };
        Root.KeyboardAccelerators.Add(refreshKey);
        var findKey = new KeyboardAccelerator { Key = VirtualKey.F, Modifiers = VirtualKeyModifiers.Control };
        findKey.Invoked += (_, e) => { e.Handled = true; BeginSearch(); };
        Root.KeyboardAccelerators.Add(findKey);
        Closed += (_, _) =>
        {
            _closed = true;
#if VERIFY
            Probe.Mark("closing");
#endif
            Root.ActualThemeChanged -= DashboardThemeChanged;
            DetachWindowMetrics();
            DetachWeatherDevice();
            StopNavTimers();
            StopExtensions();
            CancelLocation();
            _timer.Stop();
            ++_requestId;
            _decode?.Cancel();
            FinishMicroMotion();
            CloseForecast();
            _ambience.Dispose();
            _weatherRequest?.Cancel();
            _searchRequest?.Cancel();
            _ui.AnimationsEnabledChanged -= MotionChanged;
            _ui.TextScaleFactorChanged-=AppearanceChanged;
            _ui.ColorValuesChanged-=AppearanceChanged;
            _atmosphere.Dispose();
#if VERIFY
            Probe.Mark("closed");
#endif
        };
        Root.Loaded += StartDashboard;
        async void StartDashboard(object sender, RoutedEventArgs args)
        {
            Root.Loaded -= StartDashboard;
#if VERIFY
            Probe.Mark("loaded");
#endif
            Layout();
            Repaint();
            // The empty ScrollViewer cannot take focus until its content arrives.
            if (Empty.Visibility == Visibility.Visible) OfflineDemo.Focus(FocusState.Programmatic);
            if(App.OfflineTest)return;
            _timer.Start();
            await LoadCityAsync(_vm.Target);
#if VERIFY
            Probe.Mark(_closed ? "callback_after_close" : "callback");
#endif
            if (!_closed && App.OpenHourly && _vm.Report != null) RevealForecastPanel(true);
        }
    }

    // Exercise the actual shipped binaries without activating a window or using the normal profile.
    internal async void CheckReleaseAsync()
    {
        try
        {
            if(App.OfflineTest)
            {
                await CheckOfflineReleaseAsync();
                return;
            }
            for (int i=0; i<220 && (_vm.Report == null || _loading || Week.Children.Count<7 ||
                _timeline == null || TimeCells.Children.Count!=Slots || HourPlot.ActualWidth<100 || !HourPlot.IsLoaded); i++)
                await Task.Delay(100);
            if (_vm.Report is not { IsCached:false, Hours.Length:>=24, Days.Length:7 }) return;
            if (_timeline==null || Week.Children.Count!=7 || TimeCells.Children.Count!=Slots || !HourPlot.IsLoaded)
            { Environment.ExitCode=14; return; }
            Environment.ExitCode=13;
            if (!await CheckHourlyRelease()) return;
            Environment.ExitCode=15;
            var extensions=await CheckSectionsRelease();
            if(!extensions.Ready)return;
            BuildOptions();
            BuildPlaces();
            var districtCount=PlaceIndex.All.Count(p=>!p.WholeCity);
            var cityCount=PlaceIndex.All.Count(p=>p.WholeCity);
            if(districtCount!=PlaceIndex.BundledDistrictCount || cityCount!=WeatherService.Popular.Count ||
                PlaceIndex.All.Any(p=>!File.Exists(p.ImageFile) || p.Plan==null)) { Environment.ExitCode=10; return; }
            var districtChecks=new List<string>();
            foreach(var (lat,lon,code) in new[]{(30.514,114.414,"420111"),(30.5445,114.2976,"420106"),(31.20,114.27,"420116")})
            {
                if(PlaceIndex.Locate(lat,lon,40).Certain is not {} place || place.DistrictCode!=code)
                { Environment.ExitCode=11; return; }
                SetPreview("day");
                _samplePlace=place;
                AnimateScene();
                for(int i=0;i<100 && (_isDecoding || _atmosphere.Blend.InFlight || _committed.Landscape?.Code!=code);i++)
                    await Task.Delay(45);
                if(_committed.Landscape?.Code!=code || _committed.Surface?.Plan.Code!=code || DisplayedPhoto is not { PixelWidth:>512 } ||
                    !Landmark.Text.Contains(_committed.Landscape.Landmark))
                { Environment.ExitCode=12; return; }
                districtChecks.Add(code);
            }
            // Test posture on the campus walkway. The default Wuhan aerial has no floor.
            _samplePlace=PlaceIndex.All.Single(p=>p.Code=="420111").City;
            var layers = new HashSet<Clothing>();
            var decoded = new List<string>();
            foreach (var (key,_) in Scenes)
            {
                SetPreview(key);
                layers.Add(_attire.Layer);
                for (int i=0; i<60 && (_isDecoding || _atmosphere.Blend.InFlight || _atmosphere.Blend.Key!=key || DisplayedPhoto is not {PixelWidth:>0}); i++)
                    await Task.Delay(50);
                if (_atmosphere.Blend.Key!=key || _atmosphere.Blend.InFlight || DisplayedPhoto is not {PixelWidth:>0}) return;
                decoded.Add(key);
            }
            if (layers.Count!=5 || decoded.Count!=10) { Environment.ExitCode=7; return; }
            for (int i=0; i<80 && !_atmosphere.Ready; i++) await Task.Delay(50);
            if (!_atmosphere.Ready || _atmosphere.DrawErrors!=0 || _attire.Layer!=Clothing.Parka) { Environment.ExitCode=5; return; }
            var count=_atmosphere.Frames;
            await Task.Delay(360);
            if (Motion && _atmosphere.Frames <= count) { Environment.ExitCode=6; return; }
            Environment.ExitCode=8;
            SetPreview("day");HeatSlider.Value=30;SpeedSlider.Value=0;
            async Task<bool> Reached(string key,Func<TravelerMotion,bool> test)
            {
                for(int k=0;k<120;k++)
                {
                    if(!_isDecoding && !_atmosphere.Blend.InFlight && _atmosphere.Blend.Key==key &&
                        test(_atmosphere.Motion))return true;
                    await Task.Delay(45);
                }
                return false;
            }
            if(!await Reached("day",p=>p.HatSeat==1 && p.Grip<.025f))return;
            int touches=_atmosphere.Motion.TouchCount;
            SpeedSlider.Value=34;
            if(Motion && !await Reached("day",p=>p.Grip>.98f && p.TouchCount>touches))return;
            SpeedSlider.Value=44;
            if(!await Reached("day",p=>p.Prop==HandProp.None))return;
            SetPreview("rain");
            if(!await Reached("rain",p=>p.Canopy==1))return;
            SpeedSlider.Value=42;
            if(!await Reached("rain",p=>p.Canopy==0 && p.Wearing.Hood && p.Prop==HandProp.None))return;
            Environment.ExitCode=9;
            SetPreview(null);
            await Task.Delay(800);
            if(!GoToMorning(DemoStart) || _metric!=ForecastMetric.Wind || _selectedHour!=_timeline.TomorrowMorning)return;
            await Task.Delay(240);
            if(!RestoreHour() || _metric!=ForecastMetric.Overview || _selectedHour!=_timeline.Current)return;
            if(!await Reached(SceneWeather.Live(_vm.Report).Key,p=>_committed.Landscape?.Code=="420100" &&
                _committed.Surface?.Plan.Code=="420100" && TravelerTarget.Visibility==Visibility.Collapsed &&
                _atmosphere.PresentedOutfit==null && _attire==_committedClothes))return;
            var frame = new RenderTargetBitmap();
            await frame.RenderAsync(Hero);
            if (frame.PixelWidth<=100 || frame.PixelHeight<=100 || !_atmosphere.Ready || _atmosphere.DrawErrors!=0)
            { Environment.ExitCode=3; return; }
            var result=new
            {
                passed = true, extensions, city=_vm.Report.City.Name, weatherTime=_vm.Report.Time,
                version=typeof(MainWindow).Assembly.GetName().Version?.ToString(),
                hatSeated=true, gustGripChecked=Motion, hatStowed=true, umbrellaToHood=true,
                morningWind=_vm.Report.Hours[_vm.Report.MorningIndex].Time, restoredHour=_selectedHour,
                hours=_vm.Report.Hours.Length, days=Week.Children.Count,
                forecastHours=HourCount, forecastDates=_timeline.Dates.Length, metrics=Metrics.Length,
                quarters=_timeline.ShortRain.Length, hourlyListChecked=true, decoded, cityCount, districtCount, districtChecks,
                outfits=layers.Select(x=>x.ToString()).ToArray(),
                _atmosphere.Frames, _atmosphere.DrawErrors, effectiveQuality=Quality.ToString(),
                motion=Motion, width=frame.PixelWidth,height=frame.PixelHeight,
                deviceScale=Root.XamlRoot.RasterizationScale, restoredScene=_scene
            };
            File.WriteAllText(Path.Combine(_vm.Storage,"self-test.json"),System.Text.Json.JsonSerializer.Serialize(result));
            Environment.ExitCode=0;
        }
        catch { Environment.ExitCode = 4; }
        finally { Close(); }
    }

    // Run on the uninstrumented portable release with a disposable profile.
    private async Task<bool> CheckHourlyRelease()
    {
        Directory.CreateDirectory(_vm.Storage);
        void Trace(string step) => File.AppendAllText(Path.Combine(_vm.Storage,"hourly-check.txt"),
            $"{step}  metric={_metric}  dates={_timeline.Dates.Length}  slots={Slots}  cells={TimeCells.Children.Count}  current={_timeline.Current}  selection={_selectedHour}  " +
            $"list={_list}  visible={ViewSelector.SelectedItem?.Name}  width={HourPlot.ActualWidth}  horizontal={HourScroller.ScrollableWidth}  top={HourlyCard.TransformToVisual(Scroller).TransformPoint(new Windows.Foundation.Point()).Y}\n");
        Trace("start");
        if (_timeline.Dates.Length<7 || _timeline.Current!=_selectedHour || Slots!=24) return false;
        foreach (var metric in Enum.GetValues<ForecastMetric>())
        {
            SelectMetric((int)metric);
            Trace("chart");
            if (_metric!=metric || _values.Length!=Slots || TimeCells.Children.Count!=Slots ||
                PlotTitle.Text!=Metrics[(int)metric]) return false;
        }
        SelectMetric((int)ForecastMetric.Precipitation);
        if (_timeline.ShortRain.Length==16)
        {
            SetRainRange(true);
            Trace("quarters");
            if (!_shortRain || Slots!=16 || _values.Length!=16) return false;
            SetRainRange(false);
        }
        SelectMetric(0);
        SelectDate(_timeline.Today+1);
        Trace("tomorrow");
        if (_dayIndex!=_timeline.Today+1 || _rolling) return false;
        ToCurrent();SetHourView(true);
        for(int i=0;i<40 && HourScroller.ScrollableWidth<1;i++) await Task.Delay(50);
        Trace("list");
        if (!_list || ViewSelector.SelectedItem!=ListItem || HourScroller.ScrollableWidth<1) return false;
        SetHourView(false);RevealForecastPanel(true);
        for(int i=0;i<40 && (i<2 || HourlyCard.TransformToVisual(Scroller).TransformPoint(new Windows.Foundation.Point()).Y>18);i++)
            await Task.Delay(50);
        Trace("return");
        bool result = !_list && ViewSelector.SelectedItem==GraphItem && HourPlot.ActualWidth>100 &&
            HourlyCard.TransformToVisual(Scroller).TransformPoint(new Windows.Foundation.Point()).Y<=18;
        Scroller.ChangeView(null,0,null,true);await Task.Delay(150);
        return result;
    }

    private void MotionChanged(UISettings sender, object args) =>
        DispatcherQueue.TryEnqueue(() => { if (!_closed){ AnimateScene();LayoutAtlas(); } });

    private void SaveSettings()
    {
        if (!_vm.Save()) Warn("无法保存设置", "本次更改只在当前窗口中有效。");
    }

    private void Warn(string title, string message, City? retryCity = null, bool keepPosition = false)
    {
        // A background refresh can finish while the user is reading another section.
        // Anchor the dashboard when a banner changes height above the viewport.
        double before = DashboardTop();
        Notice.Title = title;
        Notice.Message = message;
        if (retryCity == null) Notice.ActionButton = null;
        else if (Notice.ActionButton is Button current && Equals(current.Tag, retryCity))
            current.IsEnabled = true;
        else
        {
            var retry = new Button { Content = "重试", Tag = retryCity, AllowFocusWhenDisabled = true };
            AutomationProperties.SetName(retry, "重试获取" + retryCity.Name + "天气");
            retry.Click += (_, _) => { if (!_loading) _ = LoadCityAsync(retryCity); };
            Notice.ActionButton = retry;
        }
        Notice.Visibility = Visibility.Visible;
        Notice.IsOpen = true;
        if (!keepPosition) Scroller.ChangeView(null, 0, null, true);
        else AnchorDashboard(before);
    }

    private double DashboardTop() => _closed || !Dashboard.IsLoaded ? 0 :
        Dashboard.TransformToVisual(Scroller).TransformPoint(new Windows.Foundation.Point()).Y;

    private void AnchorDashboard(double previous)
    {
        if (_closed || previous >= 0 || !Dashboard.IsLoaded) return;
        Scroller.UpdateLayout();
        double delta = DashboardTop() - previous;
        if (Math.Abs(delta) > .5)
            Scroller.ChangeView(null, Math.Clamp(Scroller.VerticalOffset + delta, 0, Scroller.ScrollableHeight), null, true);
    }

    private void CloseNotice(InfoBar sender, InfoBarClosedEventArgs args)
    {
        if (_closed || sender.IsOpen) return;
        var top = DashboardTop();
        sender.Visibility = Visibility.Collapsed;
        sender.ActionButton = null;
        AnchorDashboard(top);
    }

    // Weather and geocoding wrap HTTP failures. Keep the provider's status distinct
    // from a connection failure without displaying private request URLs.
    private static string RetryHint(Exception error)
    {
        var status = (error as HttpRequestException)?.StatusCode ??
            (error.GetBaseException() as HttpRequestException)?.StatusCode;
        return status switch
        {
            System.Net.HttpStatusCode.TooManyRequests => "请求较多，请稍后重试",
            not null => "服务暂不可用，请稍后重试",
            _ when error is HttpRequestException => "请检查网络后重试",
            _ => "请稍后重试"
        };
    }

    private string ForecastHint(Exception? error = null)
    {
        if (_vm.Data.Cooldown.RetryAt is { } until)
            return $"请在本机时间 {until.ToLocalTime():M月d日 HH:mm:ss} 后重试";
        return error == null ? "暂时无法更新" : RetryHint(error);
    }

    private void RefreshNow(bool automatic = false)
    {
        if (automatic && _vm.Data.Cooldown.RetryAt != null) return;
        if (!_loading) _ = LoadCityAsync(_vm.Target, automatic);
    }

    private async Task LoadCityAsync(City city, bool automatic = false)
    {
        if (_closed) return;
        if (!automatic) DismissSearch();
        _weatherRequest?.Cancel();
        using var request = new CancellationTokenSource();
        _weatherRequest = request;
        var ct = request.Token;
        _vm.Target = city;
        _loading = true;
        NavRefresh.IsEnabled=false;
        if (_vm.Report is {} active && active.City.Id!=city.Id && _preview!=null) SetPreview(null);
        bool changed = _vm.Report?.City.Id != city.Id;
        if (changed) Notice.IsOpen = false;
        else if (Notice.ActionButton is { } retry) retry.IsEnabled = false;
        if (Retry.FocusState != FocusState.Unfocused) OfflineDemo.Focus(Retry.FocusState);
        Retry.Visibility = Visibility.Collapsed;
        Message.Text = $"正在获取{city.Name}的天气…";
        Spinner.IsActive = _vm.Report == null;
        Spinner.Visibility = Show(Spinner.IsActive);
        Refresh.IsEnabled = false;
        Busy.Visibility = Show(_vm.Report != null);
        if (changed) { if(_atlasFull) ShowFullAtlas(false,false); Scroller.ChangeView(null, 0, null, true); }
        try
        {
            var previous = changed ? await _vm.Data.ReadCacheAsync(city, ct) : null;
            if (_closed || ct.IsCancellationRequested) return;
            if (previous != null)
            {
                Apply(previous);
                Spinner.IsActive = false;
                Busy.Visibility = Visibility.Visible;
            }
            var weather = await _vm.Data.GetAsync(city, ct, previous);
            if (_closed || ct.IsCancellationRequested) return;
            // A failed live refresh can return exactly the object already on screen.
            if (!ReferenceEquals(weather, previous)) Apply(weather);
            if (weather.IsCached)
                Warn("正在查看缓存", $"{ForecastHint()}。以下预报基于当地 {weather.Time:M月d日 HH:mm} 的数据。", city, !changed);
            else if (Notice.ActionButton != null) Notice.IsOpen = false;
            SaveSettings();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (HttpRequestException error)
        {
            if(ct.IsCancellationRequested)return;
            System.Diagnostics.Debug.WriteLine(error.Message);
#if VERIFY
            Probe.Write($"Weather provider failure {error.InnerException?.GetType().Name} {(error.InnerException as HttpRequestException)?.StatusCode}");
#endif
            if (_vm.Report is { } unchanged)
            {
                _vm.Target = unchanged.City;
                Warn($"{city.Name}天气更新失败", $"{ForecastHint(error)}。仍显示{unchanged.City.Name} {unchanged.Time:M月d日 HH:mm} 的数据。", city, !changed);
            }
            else
            {
                Message.Text = $"暂时无法获取{city.Name}天气，{ForecastHint(error)}";
                Retry.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            if (_weatherRequest == request && !_closed)
            {
                _weatherRequest = null;
                _loading = false;
                QueueViewport();
                Spinner.IsActive = false;
                Spinner.Visibility = Visibility.Collapsed;
                Refresh.IsEnabled = true;
                NavRefresh.IsEnabled=true;
                SyncWeatherNav();
                Busy.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void Apply(Weather weather)
    {
#if VERIFY
        ++_probeApplies;
        Probe.Mark("apply");
#endif
        // The empty window and offline scenery do not need the weather controls.
        // Build them once, immediately before the first report can make them visible.
        // A report can be cleared and recovered within the same window.
        if (!_weatherControlsReady)
        {
            SetupForecast();
            SetUpWeatherNav();
            _weatherControlsReady = true;
        }
        bool changed = _vm.Report?.City.Id != weather.City.Id;
        if (changed) { ++_forecastNavigation; _lastLayer = null; _returnToHour = null; }
        LoadTimeline(weather, changed);
        _vm.Report = weather;
        StartExtensions(weather,changed);
        _lastLayer=Outfit.Choose(SceneWeather.Live(weather), _lastLayer).Layer;
        _vm.Prefs.Current = weather.City;
        WeatherText();
        DrawHours();
        DrawWeek();
        DrawDetails();
    }

    private void WeatherText()
    {
        UpdatePanels();
        if (_preview != null) { ShowDemoReadings(); return; }
        if (_vm.Report is not { } w) { AnimateScene(); return; }
        Place.Text = PlaceLabel(w.City);
        AutomationProperties.SetName(Place, w.City.Name);
        var locationNote = w.City.DistrictCode == null ? "" : "\n按区县代表坐标查询，邻近地点可能使用同一预报网格。";
        ToolTipService.SetToolTip(Place, w.City.Label + "  ·  " + w.TimeZone + locationNote);
        Updated.Text = $"{w.Time:HH:mm} {(w.IsCached ? "缓存" : "更新")}";
        ToolTipService.SetToolTip(Updated, $"城市当地时间 {w.Time:yyyy-MM-dd HH:mm}  ·  {w.TimeZone}");
        Temp.Text = _vm.Degree(w.Temperature);
        ToolTipService.SetToolTip(Temp, "温度单位 " + _vm.Unit);
        Condition.Text = Describe(w.Code);
        ConditionIcon.Source = ForecastBitmap(Icon(w.Code, w.IsDay));
        Feels.Text = LiveFeels(w);
        WindReading.Text = VisibleWind(SceneWeather.Live(w));
        Today.Text = $"{w.Time:M月d日}  {Weekday(w.Time)}";
        Summary.Text = w.IsCached ? $"当地 {w.Time:HH:mm} 的预报" : Outlook(w);
        WeekTitle.Text = w.IsCached ? "七日预报" : "未来七天";
        DrawStar();
        UpdateSummary();
        AnimateScene();
    }

    private void DrawStar()
    {
        bool saved = _vm.Favorite;
        StarGlyph.Glyph = saved ? "\uE735" : "\uE734";
        StarGlyph.Foreground = Contrast ? NormalInk:saved ? Ink(0xFFD577) : Ink(0xFFFFFF);
        var label = saved ? "取消收藏" : "收藏此地点";
        ToolTipService.SetToolTip(Star, label);
        AutomationProperties.SetName(Star, label);
    }

    private void Layout()
    {
        double width = Root.ActualWidth;
        if (width <= 0 || _closed) return;
        bool tight = width < 660;
        Brand.Visibility = Show(!tight);
        if (width < 675 && Locate.FocusState == FocusState.Keyboard && !_places.IsOpen)
            Cities.Focus(FocusState.Keyboard);
        Locate.Visibility = Show(width >= 675);
        if (_places.IsOpen && _placeHost != null) _placeHost.MaxHeight = MenuHeight;
        SourceLabel.Visibility = Show(width/TextScale > 490);
        Credits.Orientation = width/TextScale < 374 ? Orientation.Vertical : Orientation.Horizontal;
        Search.PlaceholderText = tight ? "搜索地点" : "搜索城市、区县或地标";
        Search.MaxWidth=Math.Min(432,360+35*(TextScale-1));
        Search.Margin=width>955?new Thickness(Math.Min(112,Math.Max(0,Actions.ActualWidth+CaptionSpace.ActualWidth-AppIdentity.ActualWidth-20)),0,0,0):new Thickness(0);
        TopBar.MinHeight=48+20*(TextScale-1);
        DrawTabs();
        double margin = width < 800 ? 14 : 24;
        Page.Padding = new Thickness(width >= 800 ? 48 : margin, 10, margin, 20);
        ArrangeWeatherNav(width);
        ShowcaseLayout(width);
        if (_committed.Key != null && !_isDecoding) UpdateCaption();
        if (_preview == null && _vm.Report is {} report) Place.Text = PlaceLabel(report.City);
        DrawDetails();
        LayoutExtensions();
    }

    private bool _themePending;
    private void DashboardThemeChanged(FrameworkElement sender, object args)
    {
        // Wait until WinUI has finished walking all of this window's theme dictionaries.
        if (_closed || _themePending) return;
        _themePending = DispatcherQueue.TryEnqueue(() =>
        {
            _themePending = false;
            Repaint();
        });
    }

    private void Repaint()
    {
        if (_closed) return;
        bool dark = Dark;
        _tabLayout = null;
        _weekReport = null;
        RenderWeatherNav();
        LayoutExtensions();
        WeatherSource.Foreground=LocationSource.Foreground=AreaSource.Foreground=Accent;
        AppWindow.TitleBar.ButtonForegroundColor = Contrast?NormalInk.Color:dark ? Colors.White : Colors.Black;
        AppWindow.TitleBar.ButtonInactiveForegroundColor = Contrast?NormalInk.Color:dark ? Colors.LightGray : Colors.DimGray;
        AppWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        AppWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        DrawTabs();
        DrawHours();
        DrawWeek();
        DrawDetails();
    }
}
