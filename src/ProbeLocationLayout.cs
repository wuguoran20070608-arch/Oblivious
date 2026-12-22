#if VERIFY
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async Task AuditLocationLayout(Func<string,FrameworkElement?,Task> shot, Action<int,int> resize)
    {
        _timer.Stop();
        _vm.Prefs.Quality = MotionQuality.Still;
        var original = _vm.Report;
        void Record(string action)
        {
            if (_closed || AppWindow == null) return;
            var size = AppWindow.ClientSize;
            TraceSurface($"{action} client={size.Width}x{size.Height} width={Root.ActualWidth} pending={_locateOnOpen} page={_locationPage} closing={_placeClosing}", _placeHost);
        }
        _places.Opened += (_,_) => Record("opened");
        _places.Closing += (_,_) => Record("closing");
        _places.Closed += (_,_) => Record("closed");
        Root.SizeChanged += (_,_) => Record("root changed");
        AppWindow.Changed += (_,e) => { if (!_closed && e.DidSizeChange) Record("client changed"); };
        int requests = _recordedWeather!.ForecastCount;
        int calls = 0;
        bool fail = false;
        ReadDeviceFix = _ =>
        {
            ++calls;
            return Task.FromResult(fail ? AreaMatch.Failure(LocationOutcome.TimedOut) : WuhanFix(46000));
        };

        async Task Open(int width)
        {
            await Size34(resize,width,500);
            Ensure34(Locate.Visibility == Show(width >= 675), "location entry visibility " + width);
            if (width >= 675)
            {
                Locate.Focus(FocusState.Keyboard);
                await Press34(Locate);
            }
            else
            {
                Cities.Focus(FocusState.Keyboard);
                await Press34(Cities);
                await OnLocationPage("我的地点");
                await Press34(LocationButton("使用当前位置"));
            }
            await OnLocationPage(fail ? "定位超时" : "你可能在武汉附近");
        }

        async Task CheckLayout(string name, bool enlarge)
        {
            var host = _placeHost!;
            var scroll = (ScrollViewer)host.Children[0];
            if (enlarge)
            {
                foreach (var label in VisibleControls<TextBlock>(host).Where(t => t.IsTextScaleFactorEnabled).ToArray())
                {
                    label.IsTextScaleFactorEnabled = false;
                    label.FontSize *= 2.25;
                }
            }
            host.UpdateLayout();
            await AwaitReview(() => scroll.ActualHeight > 0 && scroll.ViewportHeight > 0, name + " measured");
            var first = LocationButton(fail ? "重新定位" : "查看武汉全市");
            var last = LocationButton("取消");
            if (first.Foreground is Microsoft.UI.Xaml.Media.SolidColorBrush fg &&
                first.Background is Microsoft.UI.Xaml.Media.SolidColorBrush bg)
            {
                static double Luminance(Windows.UI.Color c)
                {
                    static double Linear(double v) => v <= .04045 ? v / 12.92 : Math.Pow((v+.055)/1.055,2.4);
                    return .2126*Linear(c.R/255d) + .7152*Linear(c.G/255d) + .0722*Linear(c.B/255d);
                }
                double f=Luminance(fg.Color), b=Luminance(bg.Color);
                double ratio=(Math.Max(f,b)+.05)/(Math.Min(f,b)+.05);
                Probe.Write($"BRUSH {name} foreground={fg.Color} background={bg.Color} theme={first.ActualTheme} contrast={ratio:F2}");
                if (!Contrast) Ensure34(ratio>=4.5, name+" primary text contrast");
                else Ensure34(fg.Color==PillText.Color && bg.Color==ActivePill.Color, name+" system highlight pair");
            }
            var labels = VisibleControls<TextBlock>(host).ToArray();
            Ensure34(labels.All(t => !t.IsTextTrimmed) && scroll.ScrollableWidth < 1 &&
                host.ActualHeight <= MenuHeight+1 && host.ActualWidth < Root.ActualWidth, name + " no clipping");
            Ensure34(AutomationProperties.GetHelpText(first).Contains(fail ? "定位超时" : "你可能在武汉附近") &&
                labels.Any(t => AutomationProperties.GetHeadingLevel(t)==AutomationHeadingLevel.Level2 &&
                    AutomationProperties.GetLiveSetting(t)==AutomationLiveSetting.Polite),
                name + " announced heading and first action");
            Ensure34(first.Focus(FocusState.Keyboard) && first.FocusState==FocusState.Keyboard, name+" entry focus");
            await shot(name,host);
            double top=labels[0].TransformToVisual(scroll).TransformPoint(new(0,0)).Y;
            Probe.Write($"VIEW {name} offset={scroll.VerticalOffset} title={top} viewport={scroll.ViewportHeight} extent={scroll.ExtentHeight}");
            Ensure34(top>=-1, name+" visible title");
            // Desktop FindNextElement requires SearchRoot, which rejects Next/Previous.
            // Prove each real tab stop is reachable in both directions, not physical key input.
            var stops = VisibleControls<Button>(host).Where(b => b.IsTabStop && b.IsEnabled).ToArray();
            Ensure34(stops.Length >= 3 && stops[0] == first && stops[^1] == last &&
                stops.Concat(stops.Reverse()).All(b => b.Focus(FocusState.Keyboard) && b.FocusState == FocusState.Keyboard),
                name + " forward and reverse focusable actions");
            Ensure34(last.Focus(FocusState.Keyboard), name+" cancel keyboard reachable");
            last.StartBringIntoView();
            await AwaitReview(() =>
            {
                double y=last.TransformToVisual(scroll).TransformPoint(new(0,last.ActualHeight)).Y;
                return y <= scroll.ActualHeight+1 && y > 0;
            },name + " last action visible");
            if (scroll.ScrollableHeight > 0) await shot(name+"-end",host);
        }
        await Size34(resize,675,500);
        Locate.Focus(FocusState.Keyboard);
        await Size34(resize,674,500);
        Ensure34(Cities.FocusState==FocusState.Keyboard && !SearchFocused(),"collapsing Locate transfers keyboard focus");
        foreach (var (w,dark,large,hc) in new[] { (676,false,false,false),(675,true,false,false),
            (674,false,true,false),(675,true,true,false),(674,true,false,true) })
        {
            Theme34(dark);
            Contrast=hc;
            _testScale = large ? 2.25 : 0;
            Layout();
            Repaint();
            int before = calls;
            fail = w == 674 && !hc;
            await Open(w);
            if (fail)
            {
                await CheckLayout("narrow-timeout",large);
                fail=false;
                await Press34(LocationButton("重新定位"));
                await OnLocationPage("你可能在武汉附近");
                before++;
            }
            Record("about to resize");
            await Size34(resize,w == 674 ? 676 : 674,500);
            Record($"resized calls={calls} expected={before+1}");
            Ensure34(_places.IsOpen && calls==before+1 && PlaceTitle("你可能在武汉附近"),
                "open flyout survives threshold with one request");
            await CheckLayout($"loc-{w}-{(dark?"dark":"light")}-{(hc?"contrast":large?"225":"100")}",large);
            DismissPlaces();
            await WaitForLocationClose();
            await AwaitReview(() => !_placeClosing, "flyout closed");
            Ensure34(Cities.FocusState==FocusState.Keyboard && !SearchFocused(),"focus returns to visible origin");
        }
        _testScale=0;
        Contrast=HighContrastActive();
        Layout();
        await Open(675);
        DismissPlaces();
        await WaitForLocationClose();
        Ensure34(Locate.FocusState==FocusState.Keyboard && _searchOpenEvents==0,"wide Esc returns to Locate without suggestions");
        await Open(675);
        PrepareLocationResize();
        DismissLocationOnDeactivation();
        await WaitForLocationClose();
        Ensure34(!_resumeLocation && _placeHost?.Children.Count==0,"deactivation during resize clears candidates");
        await Press34(Cities);
        await OnLocationPage("我的地点");
        Ensure34(!PlaceTitle("你可能在武汉附近"),"manual menu is clean on re-entry");
        DismissPlaces();
        await WaitForLocationClose();
        Ensure34(requests==_recordedWeather.ForecastCount && _vm.Report==original &&
            _atmosphere.DrawErrors == 0,"layout changes do not confirm a location");
        Probe.Write($"PASS {_checks34} location layout checks");
    }

    private async Task MeasureLocationPanel()
    {
        _timer.Stop();
        _vm.Prefs.Quality=MotionQuality.Still;
        var baseline = _vm.Report;
        int active = 0, peak = 0, attempts = 0;
        string file = Path.Combine(Probe.Dir, "location.csv");
        File.WriteAllText(file,"Radius,Round,ReadMs,MatchMs,UiAfterMatchMs,OpenToReadyMs,ActiveAtClose\n");
        foreach (int radius in new[] {17000,46000,50001})
        {
            for (int i = 0; i < 30; ++i)
            {
                double read = -1, match = -1, ready = -1;
                var clock = Stopwatch.StartNew();
                ReadDeviceFix = async ct =>
                {
                    attempts++;
                    peak = Math.Max(peak, ++active);
                    try
                    {
                        var start = clock.Elapsed.TotalMilliseconds;
                        await Task.Delay(35,ct);
                        var acquired = clock.Elapsed.TotalMilliseconds;
                        read = acquired - start;
                        var result = WuhanFix(radius);
                        ready = clock.Elapsed.TotalMilliseconds;
                        match = ready-acquired;
                        return result;
                    }
                    finally { --active; }
                };
                await Press34(Locate,1);
                await OnLocationPage(radius==50001 ? "暂时无法判断所在城市" : "你可能在武汉附近");
                double total = clock.Elapsed.TotalMilliseconds;
                await Press34(LocationButton("取消"),1);
                await WaitForLocationClose();
                if (active != 0 || _vm.Report != baseline || read < 0 || match < 0 || ready < 0)
                    throw new InvalidOperationException("location timing state");
                File.AppendAllText(file,FormattableString.Invariant($"{radius},{i+1},{read:F3},{match:F4},{total-ready:F3},{total:F3},{active}\n"));
            }
        }
        Ensure34(peak==1 && attempts==90 && _finding==null && _searchOpenEvents==0,"90 cancellations, peak=1 residual=0");
        Probe.Write("PASS 90 location timings");
    }

    private async Task AuditPanelCycle(Func<string,FrameworkElement?,Task> shot, Action<int,int> resize)
    {
        _timer.Stop();
        _vm.Prefs.Quality=MotionQuality.Still;
        foreach (int w in new[] {799,800,799})
        {
            await Size34(resize,w,610);
            var anchor=w<800?SmallNav:NavThumb;
            anchor.Focus(FocusState.Keyboard);
            OpenWeatherNav(true,true);
            void RecordNav(string action) =>
                TraceSurface($"{action} index={_navIndex} state={_navItems[_navIndex].FocusState} size={_navItems[_navIndex].ActualWidth} anchor={anchor.FocusState}",NavSurface);
            RecordNav("sync");
            await AwaitReview(() => _navOpen && NavSurface.ActualHeight > 0, "keyboard opened menu");
            RecordNav("layout");
            await Task.Yield();
            RecordNav("dispatch");
            Ensure34(_navItems[_navIndex].FocusState == FocusState.Keyboard, "keyboard selected item focus");
            NavigationActivation(WindowActivationState.Deactivated);
            Ensure34(!_navOpen && !SearchFocused(), "simulated deactivation closes menu");
            NavigationActivation(WindowActivationState.CodeActivated);
            anchor.Focus(FocusState.Keyboard);
            OpenWeatherNav(true,true);
            await AwaitReview(() => _navOpen && _navItems[_navIndex].FocusState == FocusState.Keyboard, "reopened");
            await shot("menu-" + w + "-" + _checks34, NavSurface);
            Ensure34(_navOpen && EscapeView() && !_navOpen && anchor.FocusState == FocusState.Keyboard,
                "Escape restores keyboard anchor");
            OpenWeatherNav(true,true);
            await Size34(resize,w==799?800:799,610);
            var after=w==799?NavThumb:SmallNav;
            Ensure34(!_navOpen && !SearchFocused() && after.FocusState==FocusState.Keyboard,
                "crossing threshold restores visible trigger");
        }
        Ensure34(_searchOpenEvents==0,"no implicit search");
        Probe.Write($"PASS {_checks34} panel checks");
    }
}
#endif
