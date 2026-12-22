using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using System.Numerics;
using System.Diagnostics;
using Windows.UI.ViewManagement;

namespace Oblivious;

public sealed partial class MainWindow
{
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ContrastInfo {public uint Size,Flags;public nint Scheme;}
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SystemParametersInfoW")]
    private static extern bool QueryAccessibility(uint action,uint bytes,ref ContrastInfo result,uint flags);
    private static bool HighContrastActive()
    {
        var info=new ContrastInfo { Size=(uint)System.Runtime.InteropServices.Marshal.SizeOf<ContrastInfo>() };
        const uint GetHighContrast=0x0042;
        return QueryAccessibility(GetHighContrast,info.Size,ref info,0) && (info.Flags&1)!=0;
    }
    private bool Contrast=HighContrastActive();
    private double TextScale=>
#if VERIFY
        _testScale>0?_testScale:
#endif
        Math.Clamp(_ui.TextScaleFactor,1,2.25);
    private bool InteractiveMotion=>Quality!=Core.MotionQuality.Still && !_minimized && !Contrast;
    private ScalarKeyFrameAnimation? _forecastFade;
    private ScalarKeyFrameAnimation? _hourFade;
    private long _lastSelection;
    private void ForecastFeedback()
    {
        if (_forecastFade != null) HourPanel.StopAnimation(_forecastFade);
        HourPanel.Opacity = 1;
        if (!InteractiveMotion || _closed) return;
        var fade = Compositor.CreateScalarKeyFrameAnimation();
        fade.Target = "Opacity";
        fade.Duration = TimeSpan.FromMilliseconds(167);
        fade.InsertKeyFrame(0,.68f);
        fade.InsertKeyFrame(1,1,Compositor.CreateCubicBezierEasingFunction(new(.1f,.9f),new(.2f,1)));
        HourPanel.StartAnimation(fade);
        _forecastFade = fade;
    }

    private void ReadingFeedback()
    {
        long now=Stopwatch.GetTimestamp();
        if(_hourFade!=null)HourDetail.StopAnimation(_hourFade);
        HourDetail.Opacity=1;
        if(InteractiveMotion && Stopwatch.GetElapsedTime(_lastSelection,now).TotalMilliseconds>105)
        {
            var fade=Compositor.CreateScalarKeyFrameAnimation();
            fade.Target="Opacity";
            fade.Duration=TimeSpan.FromMilliseconds(83);
            var linear=Compositor.CreateLinearEasingFunction();
            fade.InsertKeyFrame(0,.35f,linear);fade.InsertKeyFrame(1,1,linear);
            HourDetail.StartAnimation(fade);_hourFade=fade;
        }
        _lastSelection=now;
    }
    private void FinishMicroMotion()
    {
        if(_forecastFade!=null)HourPanel.StopAnimation(_forecastFade);
        HourPanel.Opacity=1;
        StopDrops();
        if(_hourFade!=null)HourDetail.StopAnimation(_hourFade);
        HourDetail.Opacity=1;
    }

    private void AppearanceChanged(object sender,object args) =>
        DispatcherQueue.TryEnqueue(()=>
        {
            if(_closed)return;
            Contrast=HighContrastActive();
            _calendarPalette=null;
            if(Contrast)WeatherMap.RefreshLayerStyles();
            _detailDrawn=null;
            Layout();Repaint();WeatherText();
            if(!InteractiveMotion)FinishMicroMotion();
        });
}
