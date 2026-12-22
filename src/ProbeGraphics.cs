#if VERIFY
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using System.Net.Http;
using Oblivious.Core;

namespace Oblivious;
public sealed partial class AtlasView
{
    internal bool TestWindFallback => windFallback && !breeze.IsEnabled;
    internal bool TestReleased => windLayer==null && Surface.Source==null;
}

public sealed partial class MainWindow
{
    private async Task AuditGraphics(Func<string,FrameworkElement?,Task> shot, Action<int,int> resize)
    {
        _timer.Stop();
        _vm.Prefs.Quality=MotionQuality.Still;
        using var client = new HttpClient(new OfflineLink());
        _feeds = new Feeds(_vm.Storage, client);
        Theme34(true);
        Contrast=false;
        await Size34(resize,1110,760);
        await LoadAir();
        await Route34(4);
        await WaitAtlas34();
        var map = WeatherMap;
        map.TestStep(3);
        await Press34(map.TestPlus);
        map.TestPan();
        map.TestPick();
        await AwaitReview(() => map.SelectedName == "地图选点", "map pin");
        var frame = map.SelectedFrame;
        var camera = (map.TestCenter,map.TestZoom,map.SelectedName);
        var requests = _feeds.HttpRequests;
        var image = map.TestSurface;
        var fill = _hourFill;
        var dials = _tiles.Select(t => t.Image.Source).ToArray();
        Ensure34(image != null && fill != null && dials.Count(d => d is CanvasImageSource) == 12,
            "map, trend and all gauges available");
        map.Redraw();
        await Task.Delay(220);
        Ensure34(ReferenceEquals(image,map.TestSurface) && ReferenceEquals(fill,_hourFill), "stable surfaces before reset");
        // Exercise the window's loss notification with a real independent software device.
        // RaiseDeviceLost must never be invoked on a healthy device.
        bool Rebuilt(CanvasDevice device) => map.TestSurface?.Device == device &&
            _hourFill?.Device == device && _tiles.All(t => t.Image.Source is CanvasImageSource s && s.Device == device);
        using var replacement = new CanvasDevice(true);
        var original = _weatherDevice ?? throw new InvalidOperationException("no device");
        WeatherGraphics.TestDevice = replacement;
        WeatherDeviceLost(original, EventArgs.Empty);
        await AwaitReview(() => Rebuilt(replacement), "swap to software device");
        Probe.Write($"RESET map={map.TestSurface != image} hourly={_hourFill != fill} meters={_tiles.Where((t,i) => t.Image.Source != dials[i]).Count()}");
        Ensure34(map.TestSurface != null && map.TestSurface != image &&
            _hourFill != null && _hourFill != fill && _tiles.Where((t,i) => t.Image.Source != null &&
            t.Image.Source != dials[i]).Count()==12, "all device-dependent resources rebuilt");
        Ensure34(frame == map.SelectedFrame && camera == (map.TestCenter,map.TestZoom,map.SelectedName)
            && requests == _feeds.HttpRequests, "map retains time, camera and data without HTTP");
        await shot("after-device-event", MapHost);
        WeatherGraphics.TestDevice = null;
        WeatherDeviceLost(replacement, EventArgs.Empty);
        await AwaitReview(() => Rebuilt(original), "restore shared device");
        Ensure34(frame == map.SelectedFrame && camera == (map.TestCenter,map.TestZoom,map.SelectedName)
            && requests == _feeds.HttpRequests, "original device restored without selection changes or HTTP");
        if (AppWindow.Presenter is not OverlappedPresenter presenter) throw new InvalidOperationException("window presenter");
        presenter.Minimize(false);
        await AwaitReview(() => _minimized && !map.InViewport && !map.Running, "map paused while minimized");
        int idle=map.Samples.Count;
        await Task.Delay(900);
        Ensure34(map.Samples.Count==idle && !_atmosphere.Running,"no redraw while minimized");
        presenter.Restore(false);
        await AwaitReview(() => !_minimized && map.InViewport && map.Samples.Count>idle, "restore redraw");
        Ensure34(frame==map.SelectedFrame && map.TestHasImage,"restore retains chosen frame");
        await Route34(0);
        await AwaitReview(() => !map.InViewport && !map.Running, "viewport paused");
        idle=map.Samples.Count;
        await Task.Delay(950);
        Ensure34(map.Samples.Count==idle,"no hidden map renders");
        await Route34(4);
        Ensure34(map.SelectedFrame==frame && map.TestHasImage,"viewport restore");
        // The hidden map must release its device images but defer all drawing.
        map.Appearance(_vm.Prefs.Fahrenheit, true, Dark, Contrast, TextScale);
        map.TestSelect(2);
        if (_ui.AnimationsEnabled)
            await AwaitReview(() => map.TestWind && map.FlowCosts.Count>0, "wind sprites active");
        await Route34(0);
        await AwaitReview(() => !map.InViewport && !map.Running, "wind paused out of view");
        idle=map.Samples.Count;
        WeatherGraphics.TestDevice=replacement;
        WeatherDeviceLost(original, EventArgs.Empty);
        await AwaitReview(() => map.TestReleased && _hourFill?.Device==replacement, "offscreen graphics released");
        Ensure34(map.Samples.Count==idle && !map.Running, "deferred hidden map rebuild");
        await Route34(4);
        await AwaitReview(() => Rebuilt(replacement), "rebuild visible map on independent device");
        Ensure34(map.SelectedLayer==2 && map.SelectedFrame==frame && map.TestHasImage &&
            (!_ui.AnimationsEnabled || map.TestWind || map.TestWindFallback), "wind layer restored or static fallback");
        Probe.Write($"WIND software active={map.TestWind} fallback={map.TestWindFallback}");
        WeatherGraphics.TestDevice=null;
        WeatherDeviceLost(replacement, EventArgs.Empty);
        await AwaitReview(() => Rebuilt(original), "shared device after wind");
        Ensure34((!_ui.AnimationsEnabled || map.TestWind) && requests==_feeds.HttpRequests &&
            frame==map.SelectedFrame && camera==(map.TestCenter,map.TestZoom,map.SelectedName),
            "wind resources recreated with no extra requests or camera reset");
        await Size34(resize,2180,790);
        await Route34(1);
        Ensure34(_hourFill != null && _hourFill.SizeInPixels.Width>=_chartWidth-1, "ultrawide hourly surface");
        await shot("wide-hours", HourlyCard);
        Probe.Write($"PASS {_checks34} graphics checks");
    }
}
#endif
