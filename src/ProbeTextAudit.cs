#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Oblivious.Core;
using System.Net.Http;

namespace Oblivious;

public sealed partial class MainWindow
{
    // Combine the layout branch with larger rendered glyphs on this disposable window.
    // This is intentionally independent of global Windows text, DPI and contrast settings.
    private async Task AuditText(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        double scale=Environment.GetEnvironmentVariable("OB_TEXT") switch{"150"=>1.5,"225"=>2.25,_=>2};
        _timer.Stop();
        _vm.Prefs.Quality=MotionQuality.Still;
        _testScale=scale;
        Contrast=Environment.GetEnvironmentVariable("OB_TEXT")=="contrast";
        Theme34(false);
        Layout();
        await Size34(resize,492,760);
        using var http=new HttpClient(new OfflineLink());
        _feeds=new Feeds(_vm.Storage,http);
        var scaled=new HashSet<TextBlock>();
        static IEnumerable<TextBlock> Visit(DependencyObject root)
        {
            if(root is UIElement e && e.Visibility!=Visibility.Visible)yield break;
            if(root is TextBlock t){yield return t;yield break;}
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var child in Visit(VisualTreeHelper.GetChild(root,i)))yield return child;
        }
        async Task Capture(string name,FrameworkElement panel)
        {
            TraceSurface(name + "-layout", panel);
            panel.UpdateLayout();
            await Task.Delay(220);
            if(!Contrast)
                foreach(var t in Visit(panel).ToArray())
                    if(t.IsTextScaleFactorEnabled && scaled.Add(t)){
                        t.IsTextScaleFactorEnabled=false;
                        t.FontSize*=scale;
                    }
            await shot(name,panel);
            if(name=="trends-zoom")await shot("trend-window",Root);
            var clipped=Visit(panel).Where(t=>t.ActualWidth>0 && t.IsTextTrimmed).Select(t=>t.Text).ToArray();
            Probe.Write($"TEXT {name} trimmed={clipped.Length}, {string.Join(" / ",clipped.Take(12))}");
            Ensure34(clipped.Length==0,name+" no trimmed text in fixture");
        }
        await Route34(2);
        await Capture("week-zoom",WeekCard);
        await Size34(resize,492,470);
        await Route34(2);
        await Press34(_days[1],400);
        Ensure34(_dayPopup.IsOpen,"daily forecast flyout opens");
        var popup=(ScrollViewer)_dayPopup.Content;
        var content=(StackPanel)popup.Content;
        await Capture("day-zoom",content);
        Ensure34(_dayPopup.IsOpen && content.IsLoaded, "daily popup still open after capture");
        Ensure34(popup.ScrollableWidth<1,"daily forecast remains within popup width");
        popup.ChangeView(null,popup.ScrollableHeight,null,true);
        await Task.Delay(330);
        var last=(FrameworkElement)content.Children.Last();
        double bottom=last.TransformToVisual(popup).TransformPoint(new(0,last.ActualHeight)).Y;
        Ensure34(bottom<=popup.ActualHeight+1 && bottom>0,"end of daily forecast is reachable");
        await shot("day-window",popup);
        _dayPopup.Hide();
        await Task.Delay(260);
        await Size34(resize,492,760);
        await Route34(3);
        await Capture("detail-zoom",DetailSection);
        await Route34(4);
        await LoadAtlas();
        WeatherMap.Viewport(true);
        WeatherMap.TestSelect(6);
        await Capture("map-zoom",WeatherMap);
        await Route34(5);
        await LoadCalendar();
        Monthly.Select(0);
        await Capture("month-zoom",Monthly);
        await Route34(7);
        await Press34(Trends.TestTabs[1]);
        await Capture("trends-zoom",Trends);
        Ensure34(!_historyBusy && _daily!.HasClimate,"zoom with local reference");
        Ensure34(_searchOpenEvents==0,"enlarged type keeps suggestions closed");
        Probe.Write($"PASS {_checks34} text checks");
    }
}
#endif
