using Microsoft.Graphics.Canvas;

namespace Oblivious;

internal static class WeatherGraphics
{
#if VERIFY
    internal static CanvasDevice? TestDevice;
#endif
    internal static CanvasDevice Current =>
#if VERIFY
        TestDevice ??
#endif
        CanvasDevice.GetSharedDevice();

    // CanvasImageSource and our composition layers do not have a CanvasControl
    // to notify the other owners of a lost device. Notify only for a real loss.
    internal static bool ReportLoss(CanvasDevice? device, Exception error)
    {
        if (device == null || !device.IsDeviceLost(error.HResult)) return false;
        device.RaiseDeviceLost();
        return true;
    }
}

public sealed partial class MainWindow
{
    private CanvasDevice? _weatherDevice;

    private CanvasDevice AcquireWeatherDevice()
    {
        var device = WeatherGraphics.Current;
        if (device == _weatherDevice) return device;
        // A render may have acquired the replacement before the loss notification.
        if (_weatherDevice != null) DispatcherQueue.TryEnqueue(RebuildWeatherSurfaces);
        DetachWeatherDevice();
        _weatherDevice = device;
        device.DeviceLost += WeatherDeviceLost;
        return device;
    }

    private void DetachWeatherDevice()
    {
        if (_weatherDevice != null) _weatherDevice.DeviceLost -= WeatherDeviceLost;
        _weatherDevice = null;
    }

    private void WeatherDeviceLost(CanvasDevice sender, object args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed || sender != _weatherDevice) return;
            DetachWeatherDevice();
            RebuildWeatherSurfaces();
        });
    }

    private void RebuildWeatherSurfaces()
    {
        if (_closed) return;
        _hourFill = null;
        _detailDrawn = null;
        foreach (var tile in _tiles) tile.Image.Source = null;
        WeatherMap.InvalidateGraphics();
        QueueForecast();
        DrawDetails();
    }
}
