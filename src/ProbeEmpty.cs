#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Oblivious.Core;
using System.Net;
using System.Net.Http;

namespace Oblivious;
public sealed partial class MainWindow
{
    private sealed class ThrottledLink : HttpMessageHandler
    {
        public int Count { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Count++;
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromMinutes(30));
            return Task.FromResult(response);
        }
    }

    private async Task AuditEmpty(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        _timer.Stop();
        Theme34(false);
        await Size34(resize,492,520);
        Ensure34(_vm.Report==null && !_loading && !Spinner.IsActive && Retry.Visibility==Visibility.Visible,"offline cold start offers retry");
        Ensure34(Empty.Visibility==Visibility.Visible && Dashboard.Visibility==Visibility.Collapsed && Busy.Visibility==Visibility.Collapsed,"empty view with no fake report");
        Ensure34(!SearchFocused(),"cold start leaves search unfocused");
        await shot("offline-no-cache",Root);
        Ensure34(Retry.Focus(FocusState.Keyboard),"focus offline retry");
        await Press34(Retry);
        Ensure34(!SearchFocused(),"retry never defaults to search");
        Ensure34(Retry.IsEnabled && !_loading && Message.Text.Contains("网络"),"offline retry returns to actionable error");
        var offline = _vm.Data;
        var throttle = new ThrottledLink();
        using var http = new HttpClient(throttle);
        _vm.Data = new WeatherService(Path.Combine(Probe.Dir,"throttled"),http);
        await Press34(Retry);
        Ensure34(throttle.Count==1 && _vm.Data.Cooldown.RetryAt is { } retryAt &&
            Message.Text.Contains(retryAt.ToLocalTime().ToString("M月d日 HH:mm:ss")) && !Message.Text.Contains("网络"),
            "a throttled response gives accurate advice with no retry loop");
        Ensure34(_vm.Report==null && !_loading && Retry.IsEnabled && !SearchFocused(),"rate limit keeps recovery actions enabled");
        var originalHint = Message.Text;
        await Press34(Retry);
        RefreshNow(automatic:true);
        Ensure34(!_loading && throttle.Count==1 && Message.Text==originalHint,"Retry-After suppresses another request and auto refresh");
        await shot("throttled",Root);
        int fixes=0;
        ReadDeviceFix = _ => { fixes++; return Task.FromResult(AreaMatch.Failure(LocationOutcome.TimedOut)); };
        await Press34(Cities);
        await OnLocationPage("我的地点");
        await Press34(LocationButton("使用当前位置"));
        await OnLocationPage("定位超时");
        Ensure34(!VisibleControls<TextBlock>(_placeHost!).Any(t => t.Text.Contains("保留原地点")),
            "no previous-place claim on first launch");
        await Press34(LocationButton("取消"));
        await WaitForLocationClose();
        Ensure34(fixes==1 && throttle.Count==1 && _vm.Report==null && Retry.IsEnabled && Message.Text==originalHint &&
            !SearchFocused(),"location does not overwrite a first-launch 429");
        _vm.Data = offline;
        await Press34(OfflineDemo,720);
        Ensure34(_preview!=null && Empty.Visibility==Visibility.Collapsed && Forecast.Visibility==Visibility.Collapsed,"demo stays independent from forecast");
        Ensure34(EscapeView() && _preview==null && Empty.Visibility==Visibility.Visible,"back from demo");
        await Task.Delay(300);
        Ensure34(OfflineDemo.FocusState!=FocusState.Unfocused,"keyboard focus back on demo launcher");
        var fixture=Path.Combine(Probe.Dir,"fixture.json");
        if(File.Exists(fixture)){
            string dir=Path.Combine(Probe.Dir,"Cache");
            Directory.CreateDirectory(dir);
            File.Copy(fixture,Path.Combine(dir,"forecast-v2-"+_vm.Target.Key+".json"));
            await Press34(Retry,1000);
            for(int i=0;i<100&&_loading;i++)await Task.Delay(50);
            Ensure34(_vm.Report?.IsCached==true && !_loading && Empty.Visibility==Visibility.Collapsed,"cache recovers without restart");
            Ensure34(Notice.IsOpen && Notice.ActionButton is Button && !Spinner.IsActive && Week.Children.Count==7,"annotated cache and inline retry");
            Ensure34(Star.FocusState==FocusState.Keyboard,"focus moves to the loaded weather panel");
            Ensure34(!SearchFocused(),"recovery does not move keyboard focus to search");
            await shot("offline-restored",Root);
            Ensure34(Notice.ActionButton!.Focus(FocusState.Keyboard),"focus inline retry");
            await Press34((Button)Notice.ActionButton!,600);
            Ensure34(Notice.ActionButton?.FocusState==FocusState.Keyboard,"failed retry keeps keyboard focus on its action");
            Ensure34(!_loading && Notice.IsOpen && Notice.ActionButton?.IsEnabled==true,"banner action remains usable");
            Notice.IsOpen=false;
            await Task.Delay(450);
            Ensure34(Notice.Visibility==Visibility.Collapsed && Notice.ActionButton==null,"banner and spacing dismissed");
            Ensure34(!SearchFocused(),"dismissing the banner leaves search unfocused");
        }
        Ensure34(_searchOpenEvents==0,"no implicit search during fallback");
        _vm.Data = new WeatherService(Path.Combine(Probe.Dir,"throttled"),http);
        Search.Focus(FocusState.Keyboard);
        Search.Text = "NoLocalMatch429";
        await SearchAsync(Search.Text,true);
        Ensure34(throttle.Count==2 && Search.ItemsSource is string[] {Length:1} message &&
            message[0].Contains("稍后重试") && !message[0].Contains("网络"),"throttled search uses provider advice");
        DismissSearch();
        _vm.Data = offline;
        Probe.Write($"PASS {_checks34} cold offline checks");
    }
}
#endif
