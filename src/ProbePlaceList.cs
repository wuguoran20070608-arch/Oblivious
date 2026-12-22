#if VERIFY
using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Oblivious.Core;

namespace Oblivious;
public sealed partial class MainWindow
{
    private async Task AuditPlaceList(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _timer.Stop();
        Theme34(false);
        await Size34(resize,740,630);
        static IEnumerable<T> Find<T>(DependencyObject root) where T:DependencyObject
        {
            if(root is T t)yield return t;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var child in Find<T>(VisualTreeHelper.GetChild(root,i)))yield return child;
        }
        BuildPlaces();
        var cities=Enumerable.Range(1,500).Select(n=>new City($"地点 {n:D3}","示例地区","",30,112+n*.001)).ToArray();
        var allocated=GC.GetAllocatedBytesForCurrentThread();
        var start=Stopwatch.GetTimestamp();
        ShowList("全部收藏",cities);
        var elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
        var content=(FrameworkElement)_places.Content;
        _places.Content=new StackPanel();
        var panel=new Border{Background=NormalBackground,CornerRadius=new(8),BorderThickness=new(1),BorderBrush=Divider,
            Padding=new(12),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Child=content};
        Body.Children.Add(panel);
        await shot("long-favorites",panel);
        int visible=Find<ListViewItem>(content).Count();
        int buttons=Find<Button>(content).Count();
        Probe.Write(FormattableString.Invariant($"PLACES size={cities.Length} buttons={buttons} items={visible} setup_ms={elapsed:F2} bytes={allocated}"));
        if(Find<ListView>(content).FirstOrDefault() is { } list){
            Ensure34(list.Items.Count==500 && visible>0 && visible<70,"bounded native item containers");
            list.ScrollIntoView(list.Items[499]);
            await Task.Delay(580);
            Ensure34(Find<TextBlock>(list).Any(t=>t.Text=="地点 500"),"last item binds recycled template");
            Ensure34(Find<ListViewItem>(list).Count()<70,"bounded after scrolling to end");
            await shot("long-favorites-end",panel);
            await Press34(Find<Button>(content).First(b=>AutomationProperties.GetName(b)=="返回城市列表"));
            Ensure34(!Find<ListView>(content).Any() && Find<Button>(content).Any(b=>AutomationProperties.GetName(b)=="使用当前位置"),"back to cities");
            ShowDistricts(WeatherService.Wuhan);
            await Task.Delay(400);
            await shot("district-menu",panel);
            var districts=Find<ListView>(content).Single();
            Ensure34(districts.Items.Count>1 && Find<TextBlock>(districts).Any(t=>t.Text=="全市"),"city and districts share list navigation");
        }
        panel.Child=null;Body.Children.Remove(panel);
        Probe.Write($"PASS {_checks34} places performance checks");
    }
}
#endif
