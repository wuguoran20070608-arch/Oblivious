using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using System.Net.Http;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.System;
using Windows.UI;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

public sealed partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TopBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        TopBar.SizeChanged += (_, _) => UpdateTitleBar();
        Search.SizeChanged += (_, _) => UpdateTitleBar();
        TopBar.Loaded += (_, _) =>
        {
            UpdateTitleBar();
            TopBar.XamlRoot.Changed += (_, _) => UpdateTitleBar();
            Layout();
        };
        SystemBackdrop = new MicaBackdrop();
        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "App.ico"));
        var dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96d;
        var screen = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min((int)(1180 * dpi), (int)(screen.Width * .94));
        var height = Math.Min((int)(920 * dpi), (int)(screen.Height * .955));
        AppWindow.MoveAndResize(new RectInt32(screen.X + (screen.Width - width) / 2,
            screen.Y + (screen.Height - height) / 2, width, height));
        ApplyMinimum(dpi);
        Setup();
    }
    private double _lastScale;
    private void ApplyMinimum(double dpi)
    {
        if (Math.Abs(_lastScale-dpi)<.001)return;
        _lastScale=dpi;
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = (int)(492 * dpi);
            p.PreferredMinimumHeight = (int)(470 * dpi);
        }
    }
    private void UpdateTitleBar()
    {
        if (_closed || TopBar.XamlRoot == null) return;
        var scale = TopBar.XamlRoot.RasterizationScale;
        ApplyMinimum(scale);
        CaptionSpace.Width = new GridLength(Math.Max(138, AppWindow.TitleBar.RightInset / scale));
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed || !TopBar.IsLoaded) return;
            RectInt32 Region(FrameworkElement item)
            {
                var bounds = item.TransformToVisual(Root).TransformBounds(new Windows.Foundation.Rect(
                    0, 0, item.ActualWidth, item.ActualHeight));
                return new RectInt32((int)(bounds.X * scale), (int)(bounds.Y * scale),
                    (int)Math.Ceiling(bounds.Width * scale), (int)Math.Ceiling(bounds.Height * scale));
            }
            var source = InputNonClientPointerSource.GetForWindowId(AppWindow.Id);
            source.SetRegionRects(NonClientRegionKind.Passthrough, [Region(Search), Region(Actions)]);
        });
    }
    partial void Setup();
}
