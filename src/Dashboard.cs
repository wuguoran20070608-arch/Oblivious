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
    private bool _closed, _loading, _minimized;
    private int _mode, _offset;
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
        Root.ActualThemeChanged += (_, _) => Repaint();
        Root.SizeChanged += (_, _) => Layout();
        HourPlot.SizeChanged += (_, _) => DrawHours();
        Week.SizeChanged += (_, _) => DrawWeek();
        Highlights.SizeChanged += (_, _) => DrawDetails();
        Search.TextChanged += TypeSearch;
        Search.QuerySubmitted += SubmitSearch;
        Search.LostFocus += (_, _) => _searchRequest?.Cancel();
        Search.GotFocus += (_, _) =>
        {
            if (!_routingToForecast && string.IsNullOrWhiteSpace(Search.Text))
            {
                Search.ItemsSource = _vm.Prefs.Stars.Concat(Popular).DistinctBy(c => c.Key).Take(9).ToArray();
                Search.IsSuggestionListOpen = true;
            }
        };
        Search.UpdateTextOnSelect = false;
        Cities.Flyout = _places;
        Settings.Flyout = _options;
        _places.Opening += (_, _) => BuildPlaces();
        _options.Opening += (_, _) => BuildOptions();
        _places.Content = new StackPanel();
        _options.Content = new StackPanel();
        Refresh.Click += (_, _) => RefreshNow();
        Retry.Click += (_, _) => RefreshNow();
        Star.Click += (_, _) => { _vm.ToggleStar(); SaveSettings(); DrawStar(); };
        Prev.Click += (_, _) => ChangePeriod(-1);
        Next.Click += (_, _) => ChangePeriod(1);
        SetupShowcase();
        SetUpHourNavigation();
        _timer.Tick += (_, _) => { if (!_loading && _vm.Prefs.AutoRefresh) RefreshNow(); };
        _ui.AnimationsEnabledChanged += MotionChanged;
        _ui.TextScaleFactorChanged+=AppearanceChanged;
        _ui.ColorValuesChanged+=AppearanceChanged;
        AppWindow.Changed += (_, _) =>
        {
            var minimized = AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };
            if (_minimized != minimized) { _minimized = minimized; AnimateScene(); }
        };
        var refreshKey = new KeyboardAccelerator { Key = VirtualKey.F5 };
        refreshKey.Invoked += (_, e) => { e.Handled = true; RefreshNow(); };
        Root.KeyboardAccelerators.Add(refreshKey);
        var findKey = new KeyboardAccelerator { Key = VirtualKey.F, Modifiers = VirtualKeyModifiers.Control };
        findKey.Invoked += (_, e) => { e.Handled = true; Search.Focus(FocusState.Keyboard); };
        Root.KeyboardAccelerators.Add(findKey);
        Closed += (_, _) =>
        {
            _closed = true;
            _timer.Stop();
            ++_requestId;
            FinishMicroMotion();
            _ambience.Dispose();
            _weatherRequest?.Cancel();
            _searchRequest?.Cancel();
            _ui.AnimationsEnabledChanged -= MotionChanged;
            _ui.TextScaleFactorChanged-=AppearanceChanged;
            _ui.ColorValuesChanged-=AppearanceChanged;
            _atmosphere.Dispose();
        };
        Root.Loaded += async (_, _) =>
        {
            Layout();
            Repaint();
            _timer.Start();
            await LoadCityAsync(_vm.Target);
        };
    }

    // Exercise the actual shipped binaries without activating a window or using the normal profile.
    internal async void CheckReleaseAsync()
    {
        try
        {
            for (int i=0; i<180 && (_vm.Report == null || _loading || Week.Children.Count<7); i++)
                await Task.Delay(100);
            if (_vm.Report is not { IsCached:false, Hours.Length:>=24, Days.Length:7 } ||
                Week.Children.Count != 7 || TimeCells.Children.Count != Slots) return;
            BuildOptions();
            BuildPlaces();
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
            if(!GoToMorning(DemoStart) || _mode!=2 || _selectedHour!=_vm.Report.MorningIndex)return;
            await Task.Delay(240);
            if(!RestoreHour() || _mode!=0 || _selectedHour!=0)return;
            if(!await Reached(SceneWeather.Live(_vm.Report).Key,p=>p.Wearing==_attire))return;
            var frame = new RenderTargetBitmap();
            await frame.RenderAsync(Hero);
            if (frame.PixelWidth<=100 || frame.PixelHeight<=100 || !_atmosphere.Ready || _atmosphere.DrawErrors!=0)
            { Environment.ExitCode=3; return; }
            var result=new
            {
                passed = true, city=_vm.Report.City.Name, weatherTime=_vm.Report.Time,
                version=typeof(MainWindow).Assembly.GetName().Version?.ToString(),
                hatSeated=true, gustGripChecked=Motion, hatStowed=true, umbrellaToHood=true,
                morningWind=_vm.Report.Hours[_vm.Report.MorningIndex].Time, restoredHour=_selectedHour,
                hours=_vm.Report.Hours.Length, days=Week.Children.Count, decoded,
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

    private void MotionChanged(UISettings sender, object args) =>
        DispatcherQueue.TryEnqueue(() => { if (!_closed) AnimateScene(); });

    private void SaveSettings()
    {
        if (!_vm.Save()) Warn("无法保存设置", "本次更改只在当前窗口中有效。");
    }

    private void Warn(string title, string message)
    {
        Notice.Visibility = Visibility.Visible;
        Notice.Title = title;
        Notice.Message = message;
        Notice.IsOpen = true;
        Scroller.ChangeView(null, 0, null, true);
    }

    private void CloseNotice(InfoBar sender, InfoBarClosedEventArgs args) => sender.Visibility = Visibility.Collapsed;

    private void RefreshNow() => _ = LoadCityAsync(_vm.Target);

    private async Task LoadCityAsync(City city)
    {
        if (_closed) return;
        _weatherRequest?.Cancel();
        using var request = new CancellationTokenSource();
        _weatherRequest = request;
        var ct = request.Token;
        _vm.Target = city;
        _loading = true;
        if (_vm.Report is {} active && active.City.Key!=city.Key && _preview!=null) SetPreview(null);
        Notice.IsOpen = false;
        Retry.Visibility = Visibility.Collapsed;
        Message.Text = $"正在获取{city.Name}的天气…";
        Spinner.IsActive = true;
        Refresh.IsEnabled = false;
        Busy.Visibility = Show(_vm.Report != null);
        bool changed = _vm.Report?.City.Key != city.Key;
        if (changed) { Scroller.ChangeView(null, 0, null, true); }
        try
        {
            if (changed && await _vm.Data.ReadCacheAsync(city, ct) is { } previous && !ct.IsCancellationRequested)
            {
                Apply(previous);
                Busy.Visibility = Visibility.Visible;
            }
            var weather = await _vm.Data.GetAsync(city, ct);
            if (ct.IsCancellationRequested) return;
            Apply(weather);
            if (weather.IsCached)
                Warn("正在查看缓存", $"暂时无法更新。以下预报基于当地 {weather.Time:M月d日 HH:mm} 的数据。");
            SaveSettings();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (HttpRequestException)
        {
            if(ct.IsCancellationRequested)return;
            if (_vm.Report is { } unchanged)
            {
                _vm.Target = unchanged.City;
                Warn($"{city.Name}天气更新失败", $"请检查网络。仍显示{unchanged.City.Name} {unchanged.Time:M月d日 HH:mm} 的数据。");
            }
            else
            {
                Message.Text = $"暂时无法获取{city.Name}天气，请检查网络";
                Retry.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            if (_weatherRequest == request)
            {
                _weatherRequest = null;
                _loading = false;
                Spinner.IsActive = false;
                Refresh.IsEnabled = true;
                Busy.Visibility = Visibility.Collapsed;
            }
        }
    }

    private void Apply(Weather weather)
    {
        if (_vm.Report?.City.Key!=weather.City.Key)
        {
            _lastLayer=null; _offset=_selectedHour=0;
            _returnToHour=null;
        }
        else if(_vm.Report is {} last && _selectedHour>0)
        {
            var pinned=last.Hours[_selectedHour].Time;
            _selectedHour=Math.Max(0,Array.FindIndex(weather.Hours,h=>h.Time==pinned));
        }
        _vm.Report = weather;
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
        Place.Text = w.City.Name;
        ToolTipService.SetToolTip(Place, w.City.Label + "  ·  " + w.TimeZone);
        Updated.Text = $"{w.Time:HH:mm} {(w.IsCached ? "缓存" : "更新")}";
        ToolTipService.SetToolTip(Updated, $"城市当地时间 {w.Time:yyyy-MM-dd HH:mm}  ·  {w.TimeZone}");
        Temp.Text = _vm.Degree(w.Temperature);
        ToolTipService.SetToolTip(Temp, "温度单位 " + _vm.Unit);
        Condition.Text = Describe(w.Code);
        ConditionIcon.Source = Picture("Weather/" + Icon(w.Code, w.IsDay));
        Feels.Text = LiveFeels(w);
        WindReading.Text = VisibleWind(SceneWeather.Live(w));
        ToolTipService.SetToolTip(WindReading, WindDescription(SceneWeather.Live(w)));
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
        var label = saved ? "取消收藏" : "收藏此城市";
        ToolTipService.SetToolTip(Star, label);
        AutomationProperties.SetName(Star, label);
    }

    private void Layout()
    {
        double width = Root.ActualWidth;
        if (width <= 0 || _closed) return;
        bool single = width < 960+550*(TextScale-1);
        bool tight = width < 660;
        Brand.Visibility = Show(!tight);
        Search.PlaceholderText = "搜索城市";
        Search.MaxWidth=Math.Min(432,360+35*(TextScale-1));
        Search.Margin=width>955?new Thickness(Math.Min(112,Math.Max(0,Actions.ActualWidth+CaptionSpace.ActualWidth-AppIdentity.ActualWidth-20)),0,0,0):new Thickness(0);
        TopBar.MinHeight=48+20*(TextScale-1);
        DrawTabs();
        double margin = width < 800 ? 14 : 24;
        Page.Padding = new Thickness(margin, 10, margin, 20);
        ShowcaseLayout(width);
        Grid.SetRow(WeekCard, single ? 2 : 0);
        if (single && Forecast.RowDefinitions.Count < 3)
            Forecast.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        else if (!single && Forecast.RowDefinitions.Count > 2)
            Forecast.RowDefinitions.RemoveAt(2);
        Grid.SetColumn(WeekCard, single ? 0 : 1);
        Grid.SetRowSpan(WeekCard, single ? 1 : 2);
        SideCol.Width = single ? new GridLength(0) : new GridLength(39, GridUnitType.Star);
        Forecast.ColumnSpacing = single ? 0 : 14;
        WeekCard.Height = single ? 410+178*(TextScale-1) : double.NaN;
        Highlights.Height=156+91*(TextScale-1);
        Highlights.ColumnSpacing = tight ? 8 : 14;
        HourlyCard.Padding = tight ? new Thickness(12,14,12,14) : new Thickness(18,14,18,14);
        DrawDetails();
    }

    private void Repaint()
    {
        bool dark = Dark;
        WeatherSource.Foreground=LocationSource.Foreground=Accent;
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
