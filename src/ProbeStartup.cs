#if VERIFY
using System.Diagnostics;
using Microsoft.UI.Xaml.Media;

namespace Oblivious;

public sealed partial class MainWindow
{
    internal static readonly Stopwatch StartClock = new();
    private int _probeApplies;
    private bool _firstRender;
    internal void ObserveReviewWindow()
    {
        _dayPopup.Opened += (_, _) => TraceSurface("daily-open", (Microsoft.UI.Xaml.FrameworkElement)_dayPopup.Content);
        _dayPopup.Closing += (_, _) => TraceSurface("daily-closing", (Microsoft.UI.Xaml.FrameworkElement)_dayPopup.Content);
        if (Environment.GetEnvironmentVariable("OB_SUITES") != "lifecycle") return;
        void Render(object? sender, object args)
        {
            if (_firstRender) return;
            _firstRender = true;
            Probe.Mark("render");
            CompositionTarget.Rendering -= Render;
        }
        CompositionTarget.Rendering += Render;
        Closed += (_, _) => CompositionTarget.Rendering -= Render;
    }

    private async Task AuditLifecycle()
    {
        bool fast = Environment.GetEnvironmentVariable("OB_FAST_CLOSE") == "1";
        bool empty = Environment.GetEnvironmentVariable("OB_EXPECT_EMPTY") == "1";
        for (int i = 0; i < 500; i++)
        {
            if (_firstRender && (fast || (!_loading && (empty ? Retry.IsLoaded &&
                Retry.Visibility == Microsoft.UI.Xaml.Visibility.Visible : _vm.Report != null && Week.ActualHeight > 0))))
            {
                if (_searchOpenEvents != 0 || SearchFocused() || (!fast && empty != (_vm.Report == null)))
                    throw new InvalidOperationException("Unexpected startup state");
                Probe.Mark(fast ? "fast_close" : "interactive");
                Probe.Write($"PASS lifecycle hourly={App.OpenHourly} fast={fast} empty={empty} applies={_probeApplies} loading={_loading}");
                return;
            }
            await Task.Delay(16);
        }
        throw new TimeoutException("Window never reached expected startup state");
    }

    private async Task AuditLaunch()
    {
        double rendered=-1, settled=-1;
        void Frame(object? sender,object args)
        {
            if(rendered<0)rendered=StartClock.Elapsed.TotalMilliseconds;
            if(_vm.Report!=null && !_loading && Week.ActualHeight>0 && settled<0)
                settled=StartClock.Elapsed.TotalMilliseconds;
        }
        CompositionTarget.Rendering+=Frame;
        try
        {
            for(int i=0;i<100 && settled<0;i++)await Task.Delay(45);
            if(rendered<0 || settled<rendered || _vm.Report?.IsCached!=true || _loading || _searchOpenEvents!=0 || SearchFocused())
                throw new InvalidOperationException("Launch benchmark requires a cached offline profile");
            Probe.Write(FormattableString.Invariant($"LAUNCH first_render_ms={rendered:F2} settled_render_ms={settled:F2} apply={_probeApplies}"));
            Probe.Write("PASS launch");
        }
        finally{CompositionTarget.Rendering-=Frame;}
    }
}
#endif
