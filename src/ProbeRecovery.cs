#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Oblivious.Core;
using System.Net.Http;

namespace Oblivious;

public sealed partial class MainWindow
{
    // A successful HTTP response may still contain an incomplete set of valid days.
    private sealed class IncompleteYear : HttpMessageHandler
    {
        internal int Count;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string body=++Count==1
                ? """{"daily":{"time":["2022-03-10"],"temperature_2m_max":[18],"temperature_2m_min":[12]}}"""
                : """{"daily":{"time":["2022-03-10","2022-03-11"],"temperature_2m_max":[18,16],"temperature_2m_min":[12,8]}}""";
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK){Content=new StringContent(body)});
        }
    }

    private async Task AuditRecovery(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _timer.Stop();
        _vm.Prefs.Quality=MotionQuality.Still;
        Theme34(true);
        await Size34(resize,1180,760);
        using var http=new HttpClient(new OfflineLink());
        var cache=new Feeds(_vm.Storage,http);
        var empty=new Feeds(Path.Combine(Probe.Dir,"no-secondary-cache"),http);
        var w=_vm.Report!;
        _feeds=cache;
        await Route34(4);
        await LoadAtlas();
        await Task.Delay(400);
        var map=WeatherMap;
        Ensure34(map.HasForecast,"cached regional forecast");
        map.Viewport(true);
        await shot("map-dark",Root);
        Theme34(false);
        await shot("map-light",Root);
        for(int i=0;i<8;i++){
            Contrast=i%3==0;
            Theme34(i%2==0);
            await Task.Delay(70);
            Ensure34(map.HasForecast && map.TestHasImage,"map survives theme change "+i);
        }
        Contrast=HighContrastActive();
        Theme34(true);
        await Size34(resize,492,670);
        await Route34(4);
        map.Viewport(true);
        await shot("map-compact",Root);
        ShowFullAtlas(true);
        await shot("map-expanded-compact",Root);
        ShowFullAtlas(false);
        await Size34(resize,1180,760);
        await Route34(4);
        _feeds=empty;
        await LoadCityAsync(w.City);
        await Task.Delay(550);
        double position=Scroller.VerticalOffset;
        Probe.Write($"REFRESH old map={map.HasForecast} offset={position:F1} expected={NavOffset(4):F1}");
        await Route34(4);
        await LoadAtlas();
        map.Viewport(true);
        await shot("map-failure",Root);
        Ensure34(map.HasForecast && map.TestInfo.Contains("更新失败"),"failed update preserves existing map");
        await map.TestEvent(AtlasMode.Radar);
        bool interactive=map.TestMode==AtlasMode.Radar && map.TestSubtitle.Contains("未更新");
        Probe.Write($"REFRESH interactive={interactive} mode={map.TestMode} message={map.TestSubtitle}");
        map.TestSelect(0);
        _feeds=cache;
        await Press34((Button)map.FindName("RetryMap"));
        for(int i=0;i<120&&_mapBusy;i++)await Task.Delay(40);
        Ensure34(!_mapBusy && map.HasForecast && !map.TestInfo.Contains("更新失败"),"map retry control reloads regional cache");
        _feeds=empty;
        await Route34(7);
        await LoadCalendar();
        await Task.Delay(350);
        Probe.Write($"HISTORY missing={_historyIssue} climate={_daily!.Normals.Count}");
        await Route34(9);
        await shot("history-partial",Root);
        Ensure34(_historyIssue!=null && _daily.HasClimate,"partial history keeps local climate");
        var retry=(Button)Trends.FindName("RetryHistory");
        Ensure34(retry.Visibility==Visibility.Visible,"partial history provides in-place retry");
        _feeds=cache;
        await Press34(retry);
        for(int i=0;i<120&&_historyBusy;i++)await Task.Delay(40);
        Ensure34(!_historyBusy && retry.Visibility==Visibility.Collapsed,"trend retry invokes correct load");
        Ensure34(_historyIssue==null && _daily!.HasClimate,"retry restores cached history");
        await Route34(7);
        Trends.SelectPeriod(2026,6);
        await Task.Delay(400);
        await shot("trend-restored",Root);
        Ensure34(Math.Round(Trends.TestStats[2].Average??-1,2)==5.52,"validated history after retry");
        // Remove an interior date from this isolated test book. The endpoints are both present.
        _feeds=empty;
        _daily!.Rows.Remove(new(2024,2,15));
        _daily.Rows.Remove(new(2023,3,16));
        Trends.SelectPeriod(2024,2);
        Ensure34(_yearLoad!=null,"internal gap triggers annual load");
        var superseded=_yearLoad!.Token;
        Trends.SelectPeriod(2023,3);
        Ensure34(superseded.IsCancellationRequested && _loadingYear==2023,"selecting a new year cancels previous year");
        await Task.Delay(500);
        Ensure34(retry.Visibility==Visibility.Visible && Trends.SelectedYear==2023,"year with missing days can retry");
        await Press34(retry,60);
        Ensure34(_yearLoad!=null && _loadingYear==2023,"annual retry targets selected year");
        Trends.SelectPeriod(0,0);
        await Task.Delay(400);
        Ensure34(_yearLoad==null && Trends.SelectedYear==0 && retry.Visibility==Visibility.Collapsed,"late year cannot overwrite newer period");
        var partial=new IncompleteYear();
        using var testHttp=new HttpClient(partial);
        _feeds=new Feeds(Path.Combine(Probe.Dir,"incomplete-year"),testHttp);
        Ensure34(_daily.Rows.Remove(new(2022,3,10)) && _daily.Rows.Remove(new(2022,3,11)),"test year contains both dates");
        Trends.SelectPeriod(2022,3);
        for(int i=0;i<120&&_yearLoad!=null;i++)await Task.Delay(40);
        Ensure34(partial.Count==1 && Trends.SelectedRange.Rows.Length==30,"partial year keeps usable days");
        Ensure34(retry.Visibility==Visibility.Visible,"successful but incomplete response permits retry");
        await Press34(retry);
        for(int i=0;i<120&&_yearLoad!=null;i++)await Task.Delay(40);
        Ensure34(partial.Count==2 && Trends.SelectedRange.Rows.Length==31 && retry.Visibility==Visibility.Collapsed,
            "explicit retry bypasses incomplete cache and closes the gap");
        Ensure34(interactive,"auxiliary map layers still operable after failed refresh");
        Ensure34(position>100,"same city refresh does not jump to top");
        Probe.Write($"PASS {_checks34} recovery checks");
    }
}
#endif
