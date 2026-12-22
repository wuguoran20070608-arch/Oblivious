using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    // Also available in the uninstrumented, self-contained build. No forecast,
    // location request, shared settings or installed application is involved.
    private async Task CheckOfflineReleaseAsync()
    {
        Environment.ExitCode=20;
        for(int i=0;i<200 && (!Root.IsLoaded || Root.ActualWidth<1);i++)await Task.Delay(40);
        if(!Root.IsLoaded || _vm.Report!=null || _loading || _timer.IsEnabled)return;
        Directory.CreateDirectory(_vm.Storage);
        _vm.Prefs.AutoRefresh=false;
        _vm.Prefs.ShowPerson=true;
        _vm.Prefs.Quality=MotionQuality.Still;
        var places=PlaceIndex.All.OrderBy(e=>e.Code).ToArray();
        if(places.Count(e=>e.WholeCity)!=12 || places.Length!=196)return;
        SetPreview("day");
        var cases=new List<string>();
        int people=0;
        foreach(var area in places)
        {
            _samplePlace=area.City;
            var keys=area.Code is "420111" or "420106" or "420116"
                ? Scenes.Select(s=>s.Key).ToArray():new[]{"night"};
            foreach(string key in keys)
            {
                Environment.ExitCode=21;
                SetPreview(key);
                for(int i=0;i<200 && (_isDecoding || !_atmosphere.Ready || _zooming);i++)await Task.Delay(25);
                if(_isDecoding || _committed.Surface?.Plan.Code!=area.Code ||
                    _committed.Landscape?.Code!=area.Code || _committed.Key!=key ||
                    DisplayedPhoto is not {PixelWidth:>512} || !_atmosphere.Ready ||
                    _atmosphere.Blend.InFlight || _atmosphere.Running || _atmosphere.DrawErrors!=0)
                    return;
                Environment.ExitCode=22;
                Root.UpdateLayout();
                int before=_atmosphere.Frames;
                _atmosphere.Redraw();
                bool present=TravelerTarget.Visibility==Visibility.Visible;
                if(_atmosphere.Frames<=before || present!=(_atmosphere.PresentedOutfit!=null) ||
                    present!=(area.Plan!.Contacts.Length!=0))return;
                if(present && key=="night")people++;
                cases.Add(area.Code+"-"+key);
            }
        }
        Environment.ExitCode=23;
        var bitmap=new RenderTargetBitmap();
        await bitmap.RenderAsync(Hero);
        if(bitmap.PixelWidth<400 || bitmap.PixelHeight<170 || _vm.Report!=null ||
            cases.Count!=223 || _atmosphere.DrawErrors!=0)return;
        SetPreview(null);
        await Task.Delay(90);
        if(_preview!=null || _vm.Report!=null || _atmosphere.Running || _loading)return;
        Environment.ExitCode=24;
        var assets=await Task.Run(CheckOfflineAssets);
        if(!assets.Ready || _sections.Count!=10 || Monthly.XamlRoot==null || WeatherMap.XamlRoot==null || Trends.XamlRoot==null)return;
        var result=new
        {
            passed=true, offline=true, assets, version=typeof(MainWindow).Assembly.GetName().Version?.ToString(),
            scenes=places.Length, districts=places.Count(p=>!p.WholeCity), checkedViews=cases.Count,
            scenesWithTraveller=people, _atmosphere.Frames, _atmosphere.DrawErrors,
            width=bitmap.PixelWidth, height=bitmap.PixelHeight, deviceScale=Root.XamlRoot.RasterizationScale, cases
        };
        File.WriteAllText(Path.Combine(_vm.Storage,"self-test-offline.json"),System.Text.Json.JsonSerializer.Serialize(result));
        Environment.ExitCode=0;
    }
}
