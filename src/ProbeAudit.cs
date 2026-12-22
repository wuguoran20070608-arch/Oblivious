#if VERIFY
using System.Diagnostics;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Oblivious.Core;
using Windows.Foundation;

namespace Oblivious;

public sealed partial class MainWindow
{
    private int _regionWrites;

    // Run only on an isolated test profile. Both builds use the same cached city and
    // the same glyph sizes. The simulated scale never changes Windows settings.
    private async Task AuditAsync(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        int issues=0;
        void Check(bool ok,string label)
        {
            if(!ok)issues++;
            Probe.Write((ok?"OK ":"ISSUE ")+label);
        }
        void Measure(string label,int n,Action action)
        {
            action();
            var samples=new double[n];
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<n;i++){
                long t=Stopwatch.GetTimestamp();
                action();
                samples[i]=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            Array.Sort(samples);
            Probe.Write(FormattableString.Invariant($"BENCH {label} n={n} median_ms={samples[n/2]:F4} p95_ms={samples[(int)(n*.95)]:F4} bytes/op={bytes/n}"));
        }
        _vm.Prefs.AutoRefresh=false;
        _vm.Prefs.Quality=MotionQuality.Still;
        AnimateScene();
        _timer.Stop();
        Theme34(false);
        await Size34(resize,1180,762);
        Probe.Write($"Scale {Root.XamlRoot.RasterizationScale}   high contrast {HighContrastActive()}   cached {_vm.Report!.IsCached}");
        Check(_searchOpenEvents==0,"startup search stays closed");
        Check(SystemBackdrop is MicaBackdrop && ExtendsContentIntoTitleBar,"Mica and native caption");
        if(Environment.GetEnvironmentVariable("OB_MEASURE")!="0"){
            Measure("week",30,DrawWeek);
            Measure("tabs",60,DrawTabs);
            Measure("nav-layout",60,()=>ArrangeWeatherNav(Root.ActualWidth));
            Measure("nav-paint",60,PaintNavSelection);
            Measure("dashboard-layout",30,Layout);
            int writes=_regionWrites;
            for(int i=0;i<24;i++)UpdateTitleBar();
            await Task.Delay(320);
            Probe.Write($"BENCH titlebar burst=24 writes={_regionWrites-writes}");
            if(Environment.GetEnvironmentVariable("OB_MEASURE")=="only"){
                Probe.Write("PASS benchmark");
                return;
            }
        }
        foreach(int width in new[]{492,659,660,674,675,799,800,801,955,956,1180,1460}){
            await Size34(resize,width,730);
            var scale=Root.XamlRoot.RasterizationScale;
            var rects=InputNonClientPointerSource.GetForWindowId(AppWindow.Id).GetRegionRects(NonClientRegionKind.Passthrough);
            var items=width<800?new FrameworkElement[]{SmallNav,Search,Actions}:[Search,Actions];
            Rect Box(FrameworkElement f)=>f.TransformToVisual(Root).TransformBounds(new Rect(0,0,f.ActualWidth,f.ActualHeight));
            var spare=TopBar.ActualWidth-Box(Actions).Right-AppWindow.TitleBar.RightInset/scale;
            var drag=TopBar.ActualWidth-CaptionSpace.ActualWidth-items.Sum(f=>f.ActualWidth);
            Probe.Write(FormattableString.Invariant($"BAR {width} search={Search.ActualWidth:F1} drag={drag:F1} caption-gap={spare:F1} hits={rects.Length}"));
            Check(spare>=-1 && drag>=24 && Search.ActualWidth>=125 && Box(Search).Right<=Box(Actions).Left,"search, drag area and caption space "+width);
            foreach(var f in items){
                var b=Box(f);
                Check(rects.Any(r=>r.X<=b.Left*scale+1 && r.X+r.Width>=b.Right*scale-1 &&
                    r.Y<=b.Top*scale+1 && r.Y+r.Height>=b.Bottom*scale-1),"passthrough covers "+f.Name+" at "+width);
            }
            if(width==492)await shot("small-home",Root);
        }
        if(AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            // Size34 addresses the client. At the true minimum, the outer border
            // and caption consume part of that space, especially on a scaled display.
            double scale=Root.XamlRoot.RasterizationScale;
            int w=(int)Math.Ceiling(492*scale), h=(int)Math.Ceiling(470*scale);
            Check(presenter.PreferredMinimumWidth==w && presenter.PreferredMinimumHeight==h,"window minimum follows scale");
            Root.Width=double.NaN;
            AppWindow.Resize(new Windows.Graphics.SizeInt32(w,h));
            await Task.Delay(550);
            var outer=AppWindow.Size;
            var client=AppWindow.ClientSize;
            Rect Box(FrameworkElement f)=>f.TransformToVisual(Root).TransformBounds(new Rect(0,0,f.ActualWidth,f.ActualHeight));
            double drag=TopBar.ActualWidth-CaptionSpace.ActualWidth-SmallNav.ActualWidth-Search.ActualWidth-Actions.ActualWidth;
            Probe.Write(FormattableString.Invariant($"MIN outer={outer.Width}x{outer.Height} client={client.Width}x{client.Height} layout={Root.ActualWidth:F1}x{Root.ActualHeight:F1} drag={drag:F1} search={Search.ActualWidth:F1}"));
            Check(outer.Width==w && outer.Height==h && Math.Abs(client.Width-Root.ActualWidth*scale)<=1,
                "native outer minimum with no forced content width");
            Check(drag>=24 && Search.ActualWidth>=125 && Box(SmallNav).Right<=Box(Search).Left &&
                Box(Search).Right<=Box(Actions).Left && Box(Actions).Right<=Root.ActualWidth-AppWindow.TitleBar.RightInset/scale+1,
                "minimum window leaves caption, drag and search clear");
            await Press34(SmallNav);
            Check(_navOpen && NavScroll.ScrollableHeight>0 && Box(NavSurface).Bottom<=Root.ActualHeight+1,
                "minimum window offers scrollable navigation");
            var last=_navItems[^1];
            Check(last.Focus(FocusState.Keyboard),"focus final link in shortest window");
            await Task.Delay(560);
            await shot("outer-min",Root);
            Check(Box(last).Top>=Box(NavScroll).Top-1 && Box(last).Bottom<=Box(NavScroll).Bottom+1,
                "last link can be brought fully into view");
            CloseWeatherNav(true);
            Check(!Search.IsSuggestionListOpen,"minimum navigation keeps search closed");
        }

        await Size34(resize,1080,790);
        await shot("home-light",Root);
        await Route34(2);
        await shot("week-light",Root);
        await Route34(3);
        await shot("cards-light",Root);
        await Route34(0);
        async Task Options(bool enlarged)
        {
            _testScale=enlarged?2:1;
            BuildOptions();
            var scroll=(ScrollViewer)_options.Content;
            _options.Content=new StackPanel();
            var panel=new Border{
                Background=NormalBackground,Padding=new Thickness(16),CornerRadius=new(8),BorderThickness=new(1),
                BorderBrush=Divider,Child=scroll,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,16,0)};
            Body.Children.Add(panel);
            var stack=(StackPanel)scroll.Content;
            var rows=stack.Children.OfType<Grid>().ToArray();
            var labels=rows.SelectMany(g=>g.Children.OfType<TextBlock>()).ToArray();
            if(enlarged){
                foreach(var t in labels){t.IsTextScaleFactorEnabled=false;t.FontSize*=2;}
                foreach(var c in rows.SelectMany(g=>g.Children.OfType<Control>())){c.IsTextScaleFactorEnabled=false;c.FontSize*=2;}
            }
            await shot(enlarged?"settings-200":"settings-light",panel);
            Check(rows.Length==7 && labels.Length==7,"seven setting rows");
            foreach(var g in rows){
                var label=g.Children.OfType<TextBlock>().Single();
                var control=g.Children.OfType<Control>().Single();
                Check(!label.IsTextTrimmed && label.ActualHeight>0 && AutomationProperties.GetName(control)==label.Text,"setting "+label.Text+" scale "+TextScale);
            }
            Check(scroll.ScrollableWidth<1,"no horizontal settings overflow");
            if(enlarged){
                foreach(var c in rows.SelectMany(r=>r.Children.OfType<ComboBox>()))
                    Check(c.ActualWidth>=168,"full-width setting list "+AutomationProperties.GetName(c));
                scroll.ChangeView(null,scroll.ScrollableHeight,null,true);
                await shot("settings-200-bottom",panel);
                Check(Math.Abs(scroll.VerticalOffset-scroll.ScrollableHeight)<1,"bottom settings reachable at 200 percent");
            }
            Body.Children.Remove(panel);panel.Child=null;
            _testScale=0;
        }
        await Options(false);
        await Size34(resize,492,660);
        await Options(true);
        Theme34(true);Layout();
        await Route34(2);
        await shot("week-small",Root);
        await Size34(resize,1080,790);
        await Route34(5,true);
        var previous=Monthly.StartFocus;
        Check(previous.FocusState==FocusState.Keyboard,"month tab keyboard focus");
        await Size34(resize,700,760);
        Check(Monthly.StartFocus.FocusState==FocusState.Keyboard,"month tab focus survives breakpoint");
        await Route34(7);
        await Press34(Trends.TestTabs[1]);
        var radio=Trends.AuditRadio;
        radio.Focus(FocusState.Keyboard);
        await Task.Delay(120);
        radio.IsChecked=true;
        await Task.Delay(300);
        Check(Trends.AuditRadio.FocusState==FocusState.Keyboard,"rain source retains keyboard focus");
        await shot("trend-narrow",Trends);
        Check(_searchOpenEvents==0,"no implicit suggestions");
        if(issues>0)throw new InvalidOperationException($"Audit found {issues} issues");
        Probe.Write("PASS audit");
    }
}
public sealed partial class TrendView
{
    internal RadioButton AuditRadio=>types[0];
}
#endif
