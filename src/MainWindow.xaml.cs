using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System.Runtime.InteropServices;
using Windows.Graphics;

namespace Oblivious;

internal static class DisplayMetrics
{
    internal static float DrawingDpi(XamlRoot? root)
    {
#if VERIFY
        if (Probe.RasterScale is { } simulated) return 96 * simulated;
#endif
        return 96 * (float)(root?.RasterizationScale ?? 1);
    }

    internal static RectInt32 PixelBounds(Windows.Foundation.Rect bounds, double scale)
    {
        int x = (int)Math.Floor(bounds.Left * scale), y = (int)Math.Floor(bounds.Top * scale);
        return new(x, y, (int)Math.Ceiling(bounds.Right * scale) - x, (int)Math.Ceiling(bounds.Bottom * scale) - y);
    }
}

public sealed partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    private XamlRoot? _windowRoot;
    private double _lastScale;
    private bool _titleBarPending;
    private RectInt32[] _lastRegions = [];

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TopBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        TopBar.SizeChanged += (_, _) => UpdateTitleBar();
        Actions.SizeChanged += (_, _) => UpdateTitleBar();
        Search.SizeChanged += (_, _) => UpdateTitleBar();
        TopBar.Loaded += (_, _) =>
        {
            if (_windowRoot != TopBar.XamlRoot)
            {
                if (_windowRoot != null) _windowRoot.Changed -= RootMetricsChanged;
                _windowRoot = TopBar.XamlRoot;
                _windowRoot.Changed += RootMetricsChanged;
            }
            UpdateTitleBar();
        };
        SystemBackdrop = new MicaBackdrop();
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "App.ico"));
        var dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96d;
        var screen = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min((int)(1180 * dpi), (int)(screen.Width * .94));
        var height = Math.Min((int)(920 * dpi), (int)(screen.Height * .955));
        AppWindow.MoveAndResize(new RectInt32(screen.X + (screen.Width - width) / 2,
            screen.Y + (screen.Height - height) / 2, width, height));
        UpdateWindowScale(dpi);
        Setup();
        AppWindow.Changed += WindowMetricsChanged;
    }

    private void UpdateWindowScale(double scale, bool presenterChanged = false)
    {
        bool changed = Math.Abs(_lastScale - scale) >= .001;
        if (!changed && !presenterChanged) return;
        bool redraw = changed && _lastScale > 0;
        _lastScale = scale;
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = (int)Math.Ceiling(492 * scale);
            p.PreferredMinimumHeight = (int)Math.Ceiling(470 * scale);
        }
        // A monitor change can leave the size in DIPs unchanged. Whichever event
        // arrives first must invalidate the raster layers, even with motion off.
        if (redraw) RefreshRasterSurfaces();
    }

    private void RefreshRasterSurfaces()
    {
        QueueForecast();
        WeatherMap.Redraw();
        if (!_atmosphere.Running) _atmosphere.Redraw();
    }

    private void RootMetricsChanged(XamlRoot sender, XamlRootChangedEventArgs args)
    {
        if (_closed) return;
        UpdateTitleBar();
    }

    private void WindowMetricsChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (_closed) return;
        if (args.DidSizeChange) PrepareLocationResize();
        if (args.DidPresenterChange) _lastRegions = [];
        if (args.DidPresenterChange || args.DidSizeChange) UpdateTitleBar(args.DidPresenterChange);
        var minimized = sender.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized };
        if (_minimized == minimized) return;
        _minimized = minimized;
        AnimateScene();
        QueueViewport();
        SyncPrecipitationMotion();
    }

    private void DetachWindowMetrics()
    {
        AppWindow.Changed -= WindowMetricsChanged;
        if (_windowRoot != null) _windowRoot.Changed -= RootMetricsChanged;
        _windowRoot = null;
    }

    // XAML layout uses DIPs. Only the final non-client rectangles use physical pixels.
    private void UpdateTitleBar(bool presenterChanged = false)
    {
        if (_closed || TopBar.XamlRoot is not { } root) return;
        var scale = root.RasterizationScale;
        UpdateWindowScale(scale, presenterChanged);
        double left = AppWindow.TitleBar.LeftInset / scale;
        double right = Math.Max(138, AppWindow.TitleBar.RightInset / scale);
        if (Math.Abs(TopBar.Padding.Left - left) > .01) TopBar.Padding = new Thickness(left, 0, 0, 0);
        if (Math.Abs(CaptionSpace.Width.Value - right) > .01) CaptionSpace.Width = new GridLength(right);
        if (_titleBarPending) return;
        _titleBarPending = DispatcherQueue.TryEnqueue(CommitTitleBarRegions);
    }

    private void CommitTitleBarRegions()
    {
        _titleBarPending = false;
        if (_closed || !TopBar.IsLoaded || TopBar.XamlRoot is not { } root) return;
        double scale = root.RasterizationScale;
        RectInt32 Region(FrameworkElement item)
        {
            var bounds = item.TransformToVisual(Root).TransformBounds(
                new Windows.Foundation.Rect(0, 0, item.ActualWidth, item.ActualHeight));
            return DisplayMetrics.PixelBounds(bounds, scale);
        }
        RectInt32[] regions = SmallNav.Visibility == Visibility.Visible
            ? [Region(SmallNav), Region(Search), Region(Actions)] : [Region(Search), Region(Actions)];
        if (regions.Any(r => r.Width <= 0 || r.Height <= 0) || regions.SequenceEqual(_lastRegions)) return;
        var source = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
        source.SetRegionRects(NonClientRegionKind.Passthrough, regions);
        _lastRegions = regions;
#if VERIFY
        ++_regionWrites;
#endif
    }
    partial void Setup();
}
