#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Oblivious.Core;
using System.Net.Http;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async Task CheckLocationRaces(Func<string,FrameworkElement?,Task> shot)
    {
        int calls = 0;
        var wuchang = PlaceIndex.All.Single(e => e.Code == "420106").City;
        var pending = new TaskCompletionSource<AreaMatch>(TaskCreationOptions.RunContinuationsAsynchronously);
        ReadDeviceFix = _ => { ++calls; return pending.Task; };
        await Press34(Locate);
        await OnLocationPage("正在定位");
        await FindDistrict();
        Ensure34(!Locate.IsEnabled && _finding != null && calls == 1, "L7 repeated click ignored");
        await shot("locating", LocationSurface);
        await Press34(LocationButton("取消定位"));
        await OnLocationPage("我的地点");
        Ensure34(Locate.IsEnabled && _finding == null, "L7 cancel restores manual selection immediately");
        var next = new TaskCompletionSource<AreaMatch>(TaskCreationOptions.RunContinuationsAsynchronously);
        ReadDeviceFix = _ => { ++calls; return next.Task; };
        await Press34(LocationButton("使用当前位置"));
        var current = _finding;
        pending.SetResult(WuhanFix(50));
        await Task.Yield();
        await Task.Delay(80);
        Ensure34(calls == 2 && current != null && current == _finding && !Locate.IsEnabled,
            "L7 stale finally cannot re-enable a newer request");
        Choose(wuchang);
        next.SetResult(WuhanFix(50));
        await WaitForLocationClose();
        Ensure34(_vm.Report?.City == wuchang && _vm.Prefs.Current == wuchang, "L7 Wuchang wins over late Hongshan");

        foreach (string action in new[] {"dismiss","deactivate","demo","search"})
        {
            var before = _vm.Report;
            int queries = _recordedWeather!.ForecastCount;
            var response = new TaskCompletionSource<AreaMatch>(TaskCreationOptions.RunContinuationsAsynchronously);
            CancellationToken token = default;
            ReadDeviceFix = ct => { token = ct; return response.Task; };
            await Press34(Locate);
            await OnLocationPage("正在定位");
            switch (action)
            {
                case "dismiss": DismissPlaces(); break;
                case "deactivate": DismissLocationOnDeactivation(); break;
                case "demo": SetPreview("day"); break;
                case "search": BeginSearch(); break;
            }
            await WaitForLocationClose();
            response.SetResult(WuhanFix(50));
            await Task.Yield();
            await Task.Delay(130);
            Ensure34(token.IsCancellationRequested && _vm.Report == before && _vm.Prefs.Current == wuchang &&
                !_places.IsOpen && queries == _recordedWeather.ForecastCount, "L7 invalidated by " + action);
            if (action=="demo") SetPreview(null);
            if (action=="search")
            {
                await AwaitReview(() => SearchFocused() && Search.IsSuggestionListOpen, "intentional Ctrl+F");
                DismissSearch();
                Cities.Focus(FocusState.Keyboard);
            }
            else Ensure34(!Search.IsSuggestionListOpen, "L7 no passive search on " + action);
        }
        ReadDeviceFix = _ => Task.FromResult(PlaceIndex.Locate(35.68,139.7,50));
        await Press34(Locate);
        await OnLocationPage("此处暂无离线区县资料");
        await Press34(LocationButton("搜索地点"));
        await AwaitReview(() => SearchFocused() && Search.IsSuggestionListOpen && !_places.IsOpen, "explicit search");
        Ensure34(_vm.Report?.City == wuchang && DismissSearch(),"L7 manual search works without switching");
        Cities.Focus(FocusState.Keyboard);
    }

    private async Task CheckLocationRecovery(Func<string,FrameworkElement?,Task> shot)
    {
        int fixes = 0;
        var original = _vm.Data;
        var throttle = new ThrottledLink();
        using var client = new HttpClient(throttle);
        string folder = Directory.CreateDirectory(Path.Combine(Probe.Dir,"throttled")).FullName;
        string key = $"forecast-v2-{Wuhan.Key}.json";
        File.Copy(Path.Combine(Probe.Dir,"Cache",key), Path.Combine(folder,key));
        _vm.Data = new WeatherService(folder, client);
        try
        {
            var previous = _vm.Report!;
            await LoadCityAsync(previous.City);
            Ensure34(_vm.Report == previous && Notice.IsOpen && Notice.ActionButton is Button && throttle.Count == 1 &&
                _vm.Data.Cooldown.RetryAt != null, "L8 real 429 handler and no cached Wuchang");
            var retry = (Button)Notice.ActionButton!;
            Scroller.ChangeView(null, Math.Min(800,Scroller.ScrollableHeight),null,true);
            await Task.Delay(180);
            var offset = Scroller.VerticalOffset;
            var caption = Notice.Title;
            int applies = _probeApplies;
            ReadDeviceFix = _ => { fixes++; return Task.FromResult(fixes == 1 ?
                AreaMatch.Failure(LocationOutcome.TimedOut) : WuhanFix(46000)); };
            await Press34(Locate);
            await OnLocationPage("定位超时");
            await Press34(LocationButton("重新定位"));
            await OnLocationPage("你可能在武汉附近");
            await Press34(LocationButton("取消"));
            await WaitForLocationClose();
            Ensure34(offset > 0 && Math.Abs(Scroller.VerticalOffset-offset)<1 && Notice.IsOpen &&
                Notice.Title == caption && Notice.ActionButton == retry && fixes == 2 && throttle.Count == 1 &&
                _probeApplies == applies && _vm.Report == previous, "L8 location retry preserves scroll, retry and report");
            Scroller.ChangeView(null,0,null,true);
            await Press34(retry);
            await AwaitReview(() => !_loading, "weather retry");
            Ensure34(fixes == 2 && throttle.Count == 1 && Notice.IsOpen && retry.IsEnabled,"L8 weather retry respects cooldown, no GPS");
            await Press34(Locate);
            await OnLocationPage("你可能在武汉附近");
            await Press34(LocationButton("选择区县"));
            await OnLocationPage("武汉");
            await ChooseReviewRow("武汉 · 洪山区");
            Ensure34(_vm.Report == previous && _vm.Target == previous.City && Notice.Title.Contains("洪山区天气更新失败") &&
                Notice.Message.Contains("武昌区") && Notice.ActionButton is Button, "L8 confirmed district without cache retains report");
            await shot("weather-missing", Notice);
            await Press34(Locate);
            await OnLocationPage("你可能在武汉附近");
            await Press34(LocationButton("查看武汉全市"));
            await WaitForLocationClose();
            Ensure34(_vm.Report is { IsCached: true } cached && cached.City == Wuhan && Notice.IsOpen &&
                Notice.Title == "正在查看缓存" && Notice.Message.Contains(cached.Time.ToString("M月d日 HH:mm")) &&
                Notice.ActionButton is Button && throttle.Count == 1, "L8 confirmed city has dated cache, throttled once");
            await shot("weather-cache", Notice);
        }
        finally { _vm.Data = original; }
    }

    private async Task AuditPendingClose()
    {
        CancellationToken pending = default;
        ReadDeviceFix = async ct =>
        {
            pending = ct;
            await Task.Delay(Timeout.Infinite, ct);
            return WuhanFix(50);
        };
        await Press34(Locate);
        await OnLocationPage("正在定位");
        Ensure34(_finding != null && !pending.IsCancellationRequested, "L7 pending before window close");
        Closed += (_,_) =>
        {
            if (!_closed || _finding != null || !pending.IsCancellationRequested)
            {
                Environment.ExitCode = 1;
                Probe.Write("FAIL request survived close");
            }
            else Probe.Write("PASS L7 window close cancelled request");
        };
    }
}
#endif
