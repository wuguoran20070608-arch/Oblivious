#if VERIFY
using Microsoft.Graphics.Canvas.UI.Xaml;
using System.Net.Http;
using Windows.Foundation;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class AtlasView
{
    internal CanvasImageSource? TestSurface => Surface.Source as CanvasImageSource;
}

public sealed partial class MainWindow
{
    private void VerifySceneResolution(float scale)
    {
        var full=_atmosphere.PresentedSurface ?? throw new InvalidDataException("unbound scene");
        bool Matches(float factor) => _atmosphere.PresentedSurface is { } shown &&
            Math.Abs(shown.Size.Width-Hero.ActualWidth*factor)<2 &&
            Math.Abs(shown.Size.Height-Hero.ActualHeight*factor)<2;

        Ensure34(Matches(scale) && !_atmosphere.HasAlternate, "new viewport starts with one full surface "+scale);
        if (!AnimationAllowed) return;
        bool split=scale>1.12f;
        _vm.Prefs.Quality=MotionQuality.Light;
        AnimateScene();
        var small=_atmosphere.PresentedSurface;
        Ensure34(Matches(Math.Min(1.12f,scale)) && ReferenceEquals(full,small)!=split &&
            _atmosphere.HasAlternate==split, "light raster and bounded surface count "+scale);
        foreach(var mode in new[]{MotionQuality.Standard,MotionQuality.Light,MotionQuality.Still})
        {
            _vm.Prefs.Quality=mode;
            AnimateScene();
            bool light=mode==MotionQuality.Light;
            Ensure34(ReferenceEquals(light?small:full,_atmosphere.PresentedSurface) &&
                Matches(light?Math.Min(1.12f,scale):scale) &&
                _atmosphere.Running==(mode!=MotionQuality.Still) && _atmosphere.DrawErrors==0,
                $"reuse {mode} at {scale}");
        }
    }

    // Inject only the render scale. Never change a real monitor or the Windows text setting.
    private async Task AuditDisplay(Action<int,int> resize)
    {
        _timer.Stop();
        using var http=new HttpClient(new OfflineLink());
        _feeds=new Feeds(_vm.Storage,http);
        _vm.Prefs.Quality=MotionQuality.Still;
        Contrast=false;
        AnimateScene();
        Theme34(false);
        await Size34(resize,1100,780);
        float[] scales=[1,1.25f,1.5f,1.75f,2,1];
        var rect=new Rect(31.5,4.75,215.25,38);
        foreach(var scale in scales)
        {
            Probe.RasterScale=_atmosphere.SurfaceScale=scale;
            RefreshRasterSurfaces();
            await Task.Delay(300);
            var box=DisplayMetrics.PixelBounds(rect,scale);
            Ensure34(box.X<=rect.Left*scale && box.Y<=rect.Top*scale &&
                box.X+box.Width>=rect.Right*scale && box.Y+box.Height>=rect.Bottom*scale &&
                box.Width<rect.Width*scale+2 && box.Height<rect.Height*scale+2,"rounded non-client bounds "+scale);
            Ensure34(_atmosphere.Ready && Math.Abs(_atmosphere.SurfaceSize.Width-Hero.ActualWidth*scale)<2,
                "still scene raster "+scale);
            VerifySceneResolution(scale);
            Ensure34(_hourFill?.Dpi==96*scale && Math.Abs(_hourFill.SizeInPixels.Width-_chartWidth*scale)<2,
                "hourly raster "+scale);
        }
        await Route34(4);
        await WaitAtlas34();
        Ensure34(WeatherMap.InViewport && !WeatherMap.Running,"map in viewport is static");
        int frame=WeatherMap.SelectedFrame;
        int requests=_feeds.HttpRequests;
        foreach(var scale in scales)
        {
            Probe.RasterScale=scale;
            RefreshRasterSurfaces();
            await Task.Delay(300);
            var image=WeatherMap.TestSurface;
            Probe.Write($"DPI scale={scale}, visible={WeatherMap.InViewport} surface={image?.Dpi} bitmap={image?.SizeInPixels.Width} logical={image?.Size.Width}");
            Ensure34(WeatherMap.InViewport && image?.Dpi==96*scale && Math.Abs(image.SizeInPixels.Width-image.Size.Width*scale)<2,
                "static map raster "+scale);
        }
        Ensure34(WeatherMap.SelectedFrame==frame && requests==_feeds.HttpRequests,"DPI changes preserve map time without new requests");
        Probe.RasterScale=_atmosphere.SurfaceScale=null;
        RefreshRasterSurfaces();
        await Task.Delay(300);
        Ensure34(WeatherMap.TestSurface?.Dpi==96*Root.XamlRoot.RasterizationScale,"restore desktop render scale");
        Probe.Write($"PASS {_checks34} display checks");
    }
}
#endif
