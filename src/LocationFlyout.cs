using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Oblivious.Core;
using Windows.Devices.Geolocation;
using Windows.System;

namespace Oblivious;

public sealed partial class MainWindow
{
    private CancellationTokenSource? _finding;
    private bool _placeClosing, _locateOnOpen, _locationPage, _fromLocate, _returnToLauncher, _searchAfterPlaces;

    private bool _resizingLocation, _resumeLocation;

    private void SetupLocation()
    {
        Locate.Click += (_, _) =>
        {
            if (_closed || _finding != null || _locateOnOpen) return;
            if (_placeClosing) { _locateOnOpen = true; return; }
            if (_places.IsOpen) return;
            if (_resumeLocation) DiscardLocationPage();
            _fromLocate = _locateOnOpen = true;
            // The title's location button disappears below 675 DIP. The city button always
            // remains a valid anchor, including while the user resizes an open flyout.
            _places.ShowAt(Cities);
        };
        _places.Opened += async (_, _) =>
        {
            if (!_locateOnOpen) return;
            _locateOnOpen = false;
            await FindDistrict(progressVisible: true);
        };
        _places.Closing += (_, _) =>
        {
            _resizingLocation = false;
            _placeClosing = true;
            StopFix();
        };
        _places.Closed += (_, _) =>
        {
            _placeClosing = false;
            if (_closed) return;
            bool resume = _resizingLocation && _locationPage && !_closed && _hasFocus &&
                !_locateOnOpen && !_returnToLauncher && !_searchAfterPlaces && _finding == null;
            _resizingLocation = false;
            if (resume)
            {
                _resumeLocation = true;
                if (!DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                {
                    if (!_resumeLocation || _closed) return;
                    if (!_hasFocus || _places.IsOpen || SearchFocused() || !Cities.IsLoaded)
                    {
                        DiscardLocationPage();
                        return;
                    }
                    _places.ShowAt(Cities);
                })) DiscardLocationPage();
                return;
            }
            if (_finding != null) StopFix();
            bool search = _searchAfterPlaces, restore = _returnToLauncher;
            var origin = _fromLocate && Locate.Visibility == Visibility.Visible ? Locate
                : _places.Target == PlaceCaption ? PlaceCaption : Cities;
            _returnToLauncher = _searchAfterPlaces = false;
            DiscardLocationPage();
            if (_closed || !_hasFocus || _places.IsOpen) { _locateOnOpen = false; return; }
            // IsOpen becomes false before the closing animation has released the presenter.
            // Honour only a new explicit click that arrived during that short interval.
            if (_locateOnOpen)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (!_locateOnOpen || _closed) return;
                    if (!_hasFocus || _places.IsOpen || SearchFocused()) { _locateOnOpen = false; return; }
                    _fromLocate = true;
                    _places.ShowAt(Cities);
                });
            }
            else if (search) BeginSearch();
            else if (restore && !SearchFocused() && origin.IsLoaded) origin.Focus(FocusState.Keyboard);
        };
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
                DismissLocationOnDeactivation();
        };
    }

    // Client resize can tear down a native flyout without raising Closing. Keep only
    // its displayed local choices, never a pending fix or a dismissed confirmation.
    private void PrepareLocationResize()
    {
        if (_places.IsOpen) _resizingLocation = _locationPage && !_placeClosing && _finding == null;
    }

    private void DiscardLocationPage()
    {
        if (_locationPage) _placeHost?.Children.Clear();
        _resumeLocation = _locationPage = _fromLocate = false;
    }

    private void DismissLocationOnDeactivation()
    {
        _returnToLauncher = _searchAfterPlaces = false;
        CancelLocation();
    }

    private void PlaceKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape && _places.IsOpen)
        {
            e.Handled = true;
            DismissPlaces();
        }
        else if (e.Key == VirtualKey.F && Microsoft.UI.Input.InputKeyboardSource
            .GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
        {
            e.Handled = true;
            SearchFromPlaces();
        }
    }

    private void DismissPlaces()
    {
        _resizingLocation = _resumeLocation = false;
        _returnToLauncher = true;
        _places.Hide();
    }

    private void SearchFromPlaces()
    {
        _resizingLocation = _resumeLocation = false;
        _searchAfterPlaces = true;
        _places.Hide();
    }

    private void StopFix()
    {
        _resizingLocation = _resumeLocation = _locateOnOpen = false;
        var old = _finding;
        _finding = null;
        old?.Cancel();
        if (!_closed) Locate.IsEnabled = true;
    }

    private void CancelLocation()
    {
        if (_finding == null && !_locateOnOpen && !_locationPage) return;
        if (!_closed && _resumeLocation) DiscardLocationPage();
        StopFix();
        if (!_closed && _places.IsOpen) _places.Hide();
    }

    private void ShowManualPlaces()
    {
        StopFix();
        _locationPage = false;
        ShowCities();
        if (_placeHost?.Children[0] is ScrollViewer { Content: StackPanel home })
            home.Children.OfType<Button>().FirstOrDefault()?.Focus(FocusState.Keyboard);
    }

#if VERIFY
    // Never access device location or system settings from the automated build.
    private Func<CancellationToken,Task<AreaMatch>> ReadDeviceFix =
        _ => Task.FromResult(AreaMatch.Failure(LocationOutcome.Denied));
    private Func<Task<bool>> OpenLocationSettings = () => Task.FromResult(false);
#else
    private static async Task<bool> OpenLocationSettings() =>
        await Launcher.LaunchUriAsync(new Uri("ms-settings:privacy-location"));

    private static async Task<AreaMatch> ReadDeviceFix(CancellationToken ct)
    {
        var access = await Geolocator.RequestAccessAsync().AsTask(ct);
        ct.ThrowIfCancellationRequested();
        if (access != GeolocationAccessStatus.Allowed)
            return AreaMatch.Failure(access == GeolocationAccessStatus.Denied
                ? LocationOutcome.Denied : LocationOutcome.Unavailable);

        var locator = new Geolocator { DesiredAccuracyInMeters = 100 };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var limit = TimeSpan.FromSeconds(12);
        timeout.CancelAfter(limit);
        Geoposition position;
        try
        {
            position = await locator.GetGeopositionAsync(TimeSpan.FromMinutes(1), limit).AsTask(timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && timeout.IsCancellationRequested)
        {
            return AreaMatch.Failure(LocationOutcome.TimedOut);
        }
        ct.ThrowIfCancellationRequested();
        var fix = position.Coordinate;
        var point = fix.Point.Position;
        var source = fix.PositionSource switch
        {
            PositionSource.Satellite or PositionSource.WiFi or PositionSource.Cellular => FixSource.Measured,
            PositionSource.IPAddress or PositionSource.Obfuscated => FixSource.Approximate,
            _ => FixSource.NotCurrent
        };
        return PlaceIndex.Locate(point.Latitude, point.Longitude, fix.Accuracy, source);
    }
#endif

    private async Task FindDistrict(bool progressVisible = false)
    {
        if (_closed || _finding != null || !_places.IsOpen || _browsingArt) return;
        using var request = new CancellationTokenSource();
        _finding = request;
        Locate.IsEnabled = false;
        AreaMatch result;
        try
        {
            if (!progressVisible) ShowLocationProgress();
            result = await ReadDeviceFix(request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { return; }
        catch (UnauthorizedAccessException) { result = AreaMatch.Failure(LocationOutcome.Denied); }
        catch (Exception ex) when (ex is TimeoutException || ex.HResult is unchecked((int)0x800705B4) or unchecked((int)0x80070102))
        {
            result = AreaMatch.Failure(LocationOutcome.TimedOut);
        }
        catch (Exception) { result = AreaMatch.Failure(LocationOutcome.Unavailable); }
        finally
        {
            if (_finding == request)
            {
                _finding = null;
                if (!_closed) Locate.IsEnabled = true;
            }
        }
        if (_closed || request.IsCancellationRequested || !_locationPage || !_places.IsOpen) return;
        HandleAreaMatch(result);
    }

    private Button LocationAction(string title, Action action, bool primary = false)
    {
        var button = new Button
        {
            MinHeight = 36, HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(12, 6, 12, 6),
            Content = new TextBlock { Text = title, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center }
        };
        if (primary)
        {
            // The forecast selection uses a paired fill and text colour, including
            // the OS highlight pair for high contrast. Keep native focus and disabled states.
            button.Resources["AccentButtonBackground"] = ActivePill;
            button.Resources["AccentButtonForeground"] = PillText;
            if (!Contrast)
            {
                button.Resources["AccentButtonBackgroundPointerOver"] = Ink(0xFFDF79);
                button.Resources["AccentButtonBackgroundPressed"] = Ink(0xEBC047);
                foreach (var state in new[] { "PointerOver", "Pressed" })
                    button.Resources["AccentButtonForeground" + state] = PillText;
            }
            button.Style = MenuStyle("AccentButtonStyle");
        }
        AutomationProperties.SetName(button, title);
        button.Click += (_, _) => action();
        return button;
    }

    private void LocationPage(string title, string description, IEnumerable<Button> actions, bool pending = false, string? alternative = null)
    {
        if (_placeHost == null) return;
        _locationPage = true;
        var host = new StackPanel { Spacing = 8, Padding = new Thickness(4, 4, 12, 4) };
        var heading = new TextBlock { Text = title, Style = MenuStyle("PanelTitle") };
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        AutomationProperties.SetLiveSetting(heading, AutomationLiveSetting.Polite);
        if (pending)
        {
            var row = new Grid { ColumnSpacing = 12 };
            row.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new());
            At(row, new ProgressRing { IsActive = true, Width = 22, Height = 22 }, 0);
            At(row, heading, 1);
            host.Children.Add(row);
        }
        else host.Children.Add(heading);
        host.Children.Add(new TextBlock { Text = description, TextWrapping = TextWrapping.Wrap,
            Style = MenuStyle("BodyTextBlockStyle"), Margin = new Thickness(0,0,0,4) });
        foreach (var button in actions) host.Children.Add(button);
        if (alternative != null)
        {
            var manual = LocationAction(alternative, ShowManualPlaces);
            var cancel = LocationAction("取消", DismissPlaces);
            manual.Style = cancel.Style = MenuStyle("SubtleButtonStyle");
            var footer = new Grid { ColumnSpacing = 8, RowSpacing = 4 };
            if (TextScale <= 1.75)
            {
                footer.ColumnDefinitions.Add(new());
                footer.ColumnDefinitions.Add(new());
                At(footer, manual, 0);
                At(footer, cancel, 1);
            }
            else
            {
                footer.RowDefinitions.Add(new() { Height = GridLength.Auto });
                footer.RowDefinitions.Add(new() { Height = GridLength.Auto });
                At(footer, manual, 0);
                At(footer, cancel, 0, 1);
            }
            host.Children.Add(footer);
        }
        SetPage(host);
        var first = host.Children.OfType<Button>().First();
        AutomationProperties.SetHelpText(first, title + "。" + description);
        if (!first.Focus(FocusState.Programmatic))
            first.Loaded += (_, _) =>
            {
                if (!_closed && _places.IsOpen && _locationPage && first.IsLoaded)
                    first.Focus(FocusState.Programmatic);
            };
    }

    private void ShowLocationProgress() =>
        LocationPage("正在定位", "仅本次使用位置，设备坐标留在本机。",
            [LocationAction("取消定位", ShowManualPlaces)], true);

    private void HandleAreaMatch(AreaMatch result)
    {
        if (result.Certain is { } district) { Choose(district); return; }
        if (result.Outcome == LocationOutcome.DistrictChoices)
        {
            ShowList("请选择所在区县", result.Candidates.Concat(result.Cities),
                "定位范围靠近区界。请确认区县，或查看全市天气。", ShowManualPlaces);
            return;
        }
        if (result.Outcome == LocationOutcome.CityChoices)
        {
            if (result.Cities.Length == 1) ShowCityConfirmation(result, result.Cities[0]);
            else
            {
                var choices = result.Cities.Select(city => LocationAction(city.Name,
                    () => ShowCityConfirmation(result, city))).ToList();
                LocationPage("请选择所在城市", "定位范围涉及多个城市。先选城市，再查看全市或指定区县。", choices, alternative: "其他地点");
            }
            return;
        }
        ShowLocationError(result.Outcome);
    }

    private void ShowCityConfirmation(AreaMatch result, City city)
    {
        bool multiple = result.Cities.Length > 1;
        var choices = new List<Button>
        {
            LocationAction($"查看{city.Name}全市", () => Choose(city), true),
            LocationAction("选择区县", () => ShowDistricts(city, result.Candidates, () => ShowCityConfirmation(result, city)))
        };
        if (multiple) choices.Add(LocationAction("返回城市选择", () => HandleAreaMatch(result)));
        LocationPage($"你可能在{city.Name}附近", "确认后才会切换地点。", choices, alternative: "其他地点");
    }

    private void ShowLocationError(LocationOutcome reason)
    {
        var (title, message) = reason switch
        {
            LocationOutcome.Denied => ("未获得位置访问权限", "可以在 Windows 位置设置中检查权限，或直接手动选择。"),
            LocationOutcome.TimedOut => ("定位超时", "Windows 未能及时返回位置。"),
            LocationOutcome.Invalid => ("位置数据无效", "Windows 返回的位置或精度无法使用。"),
            LocationOutcome.IndexUnavailable => ("本地地区资料不可用", "请检查应用目录是否完整，或直接搜索城市。"),
            LocationOutcome.OutsideCoverage => ("此处暂无离线区县资料", "可以搜索城市，也可以从地点列表中选择。"),
            LocationOutcome.UnknownCity => ("暂时无法判断所在城市", "当前的位置范围或来源不足以确定城市。"),
            _ => ("暂时无法获取位置", "稍后可重试，或直接手动选择。")
        };
        if (_vm.Report != null) message += "已保留原地点。";
        Button primary = reason switch
        {
            LocationOutcome.Denied => LocationAction("查看位置设置", () => _ = TryOpenLocationSettings(), true),
            LocationOutcome.IndexUnavailable or LocationOutcome.OutsideCoverage =>
                LocationAction("搜索地点", SearchFromPlaces, true),
            _ => LocationAction("重新定位", () => _ = FindDistrict(), true)
        };
        LocationPage(title, message, [primary], alternative: "手动选择");
    }

    private async Task TryOpenLocationSettings()
    {
        var page = _placeHost?.Children.FirstOrDefault();
        try { if (await OpenLocationSettings()) return; }
        catch (Exception) { }
        if (_closed || !_places.IsOpen || page == null || page != _placeHost?.Children.FirstOrDefault()) return;
        LocationPage("未能打开位置设置", "请在 Windows 设置中选择“隐私和安全性”下的“位置”。",
            [LocationAction("手动选择", ShowManualPlaces), LocationAction("取消", DismissPlaces)]);
    }
}
