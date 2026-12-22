#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    // Isolated, off-screen session for a separate accessibility client. The QA tool
    // must opt in to replay. Never record typed text, city names or personal data.
    private async Task ReviewInputSession()
    {
        if (_recordedWeather == null) throw new InvalidOperationException("input review requires replay");
        _timer.Stop();
        _vm.Prefs.AutoRefresh=false;
        _vm.Prefs.Quality=MotionQuality.Still;
        int calls=0;
        ReadDeviceFix = _ => { ++calls; return Task.FromResult(WuhanFix(46000)); };
        Title = "Oblivious · QA · Input";
        Locate.Focus(FocusState.Keyboard);
        Probe.Write("READY input review");
        string? last = null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!_closed && clock.Elapsed.TotalSeconds < 300 && !File.Exists(Path.Combine(Probe.Dir,"complete.flag")))
        {
            var focused = FocusManager.GetFocusedElement(Root.XamlRoot) as FrameworkElement;
            var position = _placeHost == null ? -1 : Array.FindIndex(VisibleControls<Button>(_placeHost)
                .Where(b => b.IsTabStop).ToArray(),b=>b.FocusState!=FocusState.Unfocused);
            string line = $"focus={focused?.Name} role={focused?.GetType().Name} nav={_navOpen} section={_navIndex} " +
                $"places={_places.IsOpen} entry={position} requests={calls} search={SearchFocused()} suggestions={Search.IsSuggestionListOpen}";
            if (last != line) Probe.Write(line);
            last=line;
            await Task.Delay(100);
        }
        if (_closed) return;
        if (_places.IsOpen) { DismissPlaces(); await WaitForLocationClose(); }
        Probe.Write($"PASS input observation ended, reads={calls} errors={_atmosphere.DrawErrors}");
    }
}
#endif
