#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

public sealed partial class MainWindow
{
    private static async Task AwaitReview(Func<bool> predicate, string label, int limit = 300)
    {
        for (int n = 0; n < limit; n++)
        {
            if (predicate()) return;
            await Task.Delay(20);
        }
        throw new TimeoutException(label);
    }

    private static IEnumerable<T> VisibleControls<T>(DependencyObject root) where T : FrameworkElement
    {
        if (root is UIElement e && e.Visibility != Visibility.Visible) yield break;
        if (root is T control) yield return control;
        for (int n = 0; n < VisualTreeHelper.GetChildrenCount(root); n++)
            foreach (var item in VisibleControls<T>(VisualTreeHelper.GetChild(root,n))) yield return item;
    }

    // Render the loaded XAML content. WinUI's compositor-backed popup shell can
    // produce a fully transparent RenderTargetBitmap even when the panel is visible.
    private FrameworkElement LocationSurface => _placeHost!;

    private Button LocationButton(string name) => VisibleControls<Button>(_placeHost!)
        .First(b => AutomationProperties.GetName(b) == name);
    private ListView LocationList => VisibleControls<ListView>(_placeHost!).Single();
    private bool PlaceTitle(string name) => _places.IsOpen && _placeHost != null &&
        VisibleControls<TextBlock>(_placeHost).Any(t => t.Text == name && t.IsLoaded && t.ActualHeight > 0);
    private async Task OnLocationPage(string title)
    {
        try { await AwaitReview(() => PlaceTitle(title), title); }
        catch
        {
            TraceSurface("missing page " + title, _placeHost);
            if (_placeHost != null) Probe.Write(string.Join(" | ",VisibleControls<TextBlock>(_placeHost).Select(t => t.Text)));
            throw;
        }
    }
    private async Task WaitForLocationClose() => await AwaitReview(() =>
        !_places.IsOpen && !_locationPage && _finding == null && !_loading && Locate.IsEnabled && Cities.IsEnabled,
        "picker closed and report ready");
    private async Task ChooseReviewRow(string name)
    {
        var list = LocationList;
        var row = list.Items.OfType<PlaceChoice>().First(r => r.City.Name == name);
        list.ScrollIntoView(row);
        await AwaitReview(() => list.ContainerFromItem(row) is ListViewItem { IsLoaded:true, ActualWidth:>0 }, name);
        var item = (ListViewItem)list.ContainerFromItem(row);
        Ensure34(item.IsEnabled && AutomationProperties.GetName(item).Contains(name), "accessible row " + name);
        var peer = FrameworkElementAutomationPeer.CreatePeerForElement(item);
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
        await WaitForLocationClose();
    }
    private static AreaMatch WuhanFix(double radius, FixSource source = FixSource.Measured) =>
        PlaceIndex.Locate(30.514,114.414,radius,source);

    private async Task AuditLocation(Func<string,FrameworkElement?,Task> shot, Func<string?,string,Task> reached)
    {
        _timer.Stop();
        var replay = _recordedWeather ?? throw new InvalidOperationException("locate requires recorded weather");
        var original = _vm.Report!;
        var originalCity = _vm.Prefs.Current;
        var originalStars = _vm.Prefs.Stars.ToArray();
        int forecasts = replay.ForecastCount, attempts = 0, settingsOpens = 0;
        void Fix(AreaMatch match) => ReadDeviceFix = _ => { attempts++; return Task.FromResult(match); };
        async Task Start(string title)
        {
            await Press34(Locate, 20);
            await OnLocationPage(title);
        }
        async Task Act(string name) => await Press34(LocationButton(name), 60);
        async Task Cancel()
        {
            await Act("取消");
            await WaitForLocationClose();
        }
        void Unchanged(string label) => Ensure34(ReferenceEquals(_vm.Report,original) && _vm.Prefs.Current == originalCity &&
            _vm.Prefs.Stars.SequenceEqual(originalStars) && _vm.Target == originalCity &&
            replay.ForecastCount == forecasts && !_loading && !_browsingArt &&
            _searchOpenEvents == 0 && !Search.IsSuggestionListOpen && !Notice.IsOpen, label);

        OpenLocationSettings = () => { settingsOpens++; return Task.FromResult(false); };
        await Start("未获得位置访问权限");
        Ensure34(settingsOpens == 0 && !VisibleControls<Button>(_placeHost!)
            .Any(b => AutomationProperties.GetName(b) == "重新定位"), "L6 no permission loop or automatic Settings");
        await shot("denied", LocationSurface);
        await Act("查看位置设置");
        await OnLocationPage("未能打开位置设置");
        Ensure34(settingsOpens == 1, "L6 Settings requested only on explicit click, simulated launch failed");
        await Act("手动选择");
        await OnLocationPage("我的地点");
        DismissPlaces();
        await WaitForLocationClose();
        ReadDeviceFix = _ => throw new TimeoutException();
        await Start("定位超时");
        await shot("timeout", LocationSurface);
        ReadDeviceFix = _ => throw new InvalidOperationException();
        await Act("重新定位");
        await OnLocationPage("暂时无法获取位置");
        await Cancel();
        foreach (var (result,title) in new[]
        {
            (WuhanFix(double.NaN),"位置数据无效"),
            (WuhanFix(20,FixSource.NotCurrent),"暂时无法判断所在城市"),
            (AreaMatch.Failure(LocationOutcome.IndexUnavailable),"本地地区资料不可用"),
            (PlaceIndex.Locate(35.68,139.7,50),"此处暂无离线区县资料")
        })
        {
            Fix(result);
            await Start(title);
            Unchanged("L6 " + title);
            await Cancel();
        }
        Fix(WuhanFix(20,FixSource.Approximate));
        await Start("你可能在武汉附近");
        Unchanged("L1 IP cannot select Hongshan");
        await Cancel();

        Fix(PlaceIndex.Locate(32.041,118.821,35));
        await Start("请选择所在区县");
        var rows = LocationList.Items.OfType<PlaceChoice>().ToArray();
        Ensure34(rows.Any(r => r.City.DistrictCode == "320102") && rows.Any(r => r.City.DistrictCode == "320104") &&
            rows.Any(r => r.Title == "南京 · 全市") && LocationList.SelectedIndex == -1,"L2 district boundary, no preselection");
        await shot("border-choices", LocationSurface);
        DismissPlaces();
        await WaitForLocationClose();
        Unchanged("L2 dismissed without switching");

        Fix(PlaceIndex.Locate(30.51,114.414,17000));
        await Start("你可能在武汉附近");
        await Act("选择区县");
        await OnLocationPage("武汉");
        Ensure34(LocationList.Items.Count == 14 && LocationList.Header != null, "L3 nearby districts first, all others available");
        await shot("nearby", LocationSurface);
        await Act("返回，武汉");
        await OnLocationPage("你可能在武汉附近");
        await Cancel();
        Unchanged("L3 17km cancelled");

        Fix(WuhanFix(46000));
        await Start("你可能在武汉附近");
        await shot("confirm-city", LocationSurface);
        await Act("选择区县");
        await OnLocationPage("武汉");
        Ensure34(LocationList.Items.Count == 14 && LocationList.Header == null, "L3 46km entire city list, no district inference");
        DismissPlaces();
        await WaitForLocationClose();
        await Press34(Cities);
        await OnLocationPage("我的地点");
        Ensure34(!PlaceTitle("你可能在武汉附近"), "L3 no stale suggestion after closing");
        _places.Hide();
        await WaitForLocationClose();
        await shot("cancelled",Root);
        Unchanged("L3 46km cancelled");

        Fix(PlaceIndex.Locate(22.55,113.96,46000));
        await Start("请选择所在城市");
        Ensure34(LocationButton("深圳").IsEnabled && LocationButton("广州").IsEnabled, "L4 two accessible city buttons");
        await shot("cross-city", LocationSurface);
        foreach (var name in new[] { "深圳","广州" })
        {
            await Act(name);
            await OnLocationPage("你可能在" + name + "附近");
            Unchanged("L4 browsing " + name + " is not consent");
            await Act("返回城市选择");
            await OnLocationPage("请选择所在城市");
        }
        await Act("其他地点");
        await OnLocationPage("我的地点");
        DismissPlaces();
        await WaitForLocationClose();
        Unchanged("L4 no city selected");

        foreach (var m in new[] {3000,3001,25000,25001,50000,50001})
        {
            var match = m == 3000 ? PlaceIndex.Locate(32.041,118.821,m) : WuhanFix(m);
            Fix(match);
            await Start(m == 3000 ? "请选择所在区县" : m == 50001 ? "暂时无法判断所在城市" : "你可能在武汉附近");
            if (m == 50001) await shot("no-estimate", LocationSurface);
            DismissPlaces();
            await WaitForLocationClose();
            Unchanged("L5 radius " + m);
        }
        Ensure34(attempts == 15, "one read for each explicitly requested synthetic fix");
        Fix(WuhanFix(50));
        await Press34(Locate);
        await WaitForLocationClose();
        await reached("420111",SceneWeather.Live(_vm.Report!).Key);
        Ensure34(_vm.Report?.City.DistrictCode == "420111" && _vm.Prefs.Current == _vm.Report.City &&
            replay.ForecastCount == forecasts+1,"L1 certain Hongshan applied and saved once");
        await shot("precise",Root);
        var liveBefore = _vm.Report;
        await Press34(DemoStart);
        await reached("420111","day");
        await Press34(PlaceCaption);
        Ensure34(_places.IsOpen && _browsingArt, "demo caption opens district chooser");
        await ChooseReviewRow("武汉 · 黄陂区");
        await reached("420116","day");
        Ensure34(_vm.Report==liveBefore && _vm.Prefs.Current.DistrictCode=="420111","demo does not alter live settings");
        await Press34(EndPreview);
        await reached("420111",SceneWeather.Live(liveBefore!).Key);
        await Press34(PlaceCaption);
        Ensure34(_places.IsOpen && !_browsingArt,"live caption opens forecast picker");
        await ChooseReviewRow("武汉 · 武昌区");
        await reached("420106",SceneWeather.Live(_vm.Report!).Key);
        Ensure34(_vm.Report?.City.DistrictCode=="420106","live picker changes forecast");
        await Press34(Cities);
        await Act("使用当前位置");
        await WaitForLocationClose();
        Ensure34(_vm.Report?.City.DistrictCode=="420111","menu location entry");

        foreach (int accuracy in new[] {17000,46000})
        {
            Fix(WuhanFix(accuracy));
            int before = replay.ForecastCount;
            var last = _vm.Report;
            await Start("你可能在武汉附近");
            Ensure34(_vm.Report == last && replay.ForecastCount == before,"L3 pending city confirmation");
            await Act("查看武汉全市");
            await WaitForLocationClose();
            Ensure34(_vm.Report?.City == Wuhan && replay.ForecastCount == before+1,"L3 confirmed whole city " + accuracy);
            await Start("你可能在武汉附近");
            await Act("选择区县");
            await OnLocationPage("武汉");
            await ChooseReviewRow("武汉 · 武昌区");
            Ensure34(_vm.Report?.City.DistrictCode=="420106" && replay.ForecastCount == before+2,
                "L3 confirmed Wuchang " + accuracy);
        }
        await CheckLocationRaces(shot);
        await CheckLocationRecovery(shot);
        var saved = File.ReadAllText(Path.Combine(Probe.Dir, "settings.json"));
        Ensure34(replay.UnknownLocationCount == 0 && !saved.Contains("114.414") && !saved.Contains("30.514") &&
            _vm.Prefs.Stars.SequenceEqual(originalStars),"L8 only catalogue coordinates in requests and preferences");
        Ensure34(_atmosphere.DrawErrors == 0 && !_places.IsOpen && _finding == null && !Search.IsSuggestionListOpen,
            "locate clean exit");
        Probe.Write($"PASS locate {_checks34} checks, {_atmosphere.DrawErrors} errors");
    }
}
#endif
