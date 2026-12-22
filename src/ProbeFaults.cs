#if VERIFY
using Microsoft.UI.Xaml;
using Oblivious.Core;
using System.Text.Json;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async Task Faults32(Func<string,FrameworkElement?,Task> shot)
    {
        int tests=0;
        void Check(bool ok,string title)
        {
            if(!ok)throw new InvalidDataException($"Failure {title}. Shown {_committed.Landscape?.Code}, map={_committed.Surface?.Plan.Code}, {_atmosphere.Error}");
            Probe.Write("OK "+title);
            tests++;
        }
        var live=_vm.Report;
        _vm.Prefs.AutoRefresh=false;
        _vm.Prefs.Quality=MotionQuality.Standard;
        SetPreview("night");
        PlaceEntry Resolve(string code)=>PlaceIndex.All.Single(e=>e.Code==code);
        async Task Case(string code,string? displayed,bool support,string label)
        {
            _samplePlace=Resolve(code).City;
            SetPreview("night");
            for(int i=0;i<200 && (_isDecoding || _atmosphere.Blend.InFlight ||
                _committed.Landscape?.Code!=displayed || _committed.Key!="night");i++)await Task.Delay(32);
            _atmosphere.Redraw();
            var blend=_atmosphere.Blend;
            bool reached=_committed.Landscape?.Code==displayed && _committed.Key=="night" &&
                !_isDecoding && !blend.InFlight && SkyStatus.Visibility==Visibility.Collapsed;
            Check(reached && DisplayedPhoto is {PixelWidth:>640} && _photos.Count(f=>f.ImageSource!=null)==1,label+" reached");
            Check(support ? _committed.Surface?.Plan.Code==displayed : _committed.Surface==null,label+" map");
            Check(Enumerable.Range(0,blend.Count).All(i=>i==blend.Target ||
                blend.Weight(i)==0 && blend.At(i).Surface==null && _photos[i].ImageSource==null),label+" cleared");
            Check(_vm.Report==live && _atmosphere.DrawErrors==0,label+" actual forecast unchanged");
            if(!support && displayed!=null)
            {
                var (stars,ripples,escaped,people)=_atmosphere.Measurements;
                Check(_committed.Landscape?.Uncalibrated==true && stars+ripples+escaped+people==0 &&
                    TravelerTarget.Visibility==Visibility.Collapsed && _atmosphere.PresentedOutfit==null,
                    label+" no unregistered effects");
            }
            await shot("error-"+code,Hero);
        }
        if(Environment.GetEnvironmentVariable("OB_STAGE_FAILURE")=="1")
        {
            Check(PlaceIndex.All.Count==196 && PlaceIndex.All.All(p=>p.Plan==null),"missing metadata, directory still available");
            await Case("420111","420111",false,"unavailable annotations");
            await Case("500103","500103",false,"next scene safe");
        }
        else
        {
            await Case("500103","500103",true,"reference riverfront");
            await Case("420111","420100",true,"absent district to city");
            await Case("420106","420100",true,"unreadable JPEG to city");
            await Case("310115","310115",false,"image stamp mismatch");
            await Case("120106","120106",false,"invalid local contact path");
            await Case("510108",null,false,"district and city absent to generic");
            await Case("420116","420116",true,"restored lakeshore");
        }
        // Fixture profiles use the same serialization contract as the existing releases.
        // Never inspect, overwrite or copy the user's actual settings.
        var oldPath=Path.Combine(Probe.Dir,"prior-version");
        Directory.CreateDirectory(oldPath);
        var saved=Resolve("420111").City;
        var entry=saved with {DistrictCode=null};
        var prior=new {Current=entry,Stars=new[]{entry,saved,Resolve("420106").City},
            Theme=2,Fahrenheit=true,AutoRefresh=false,Quality=1,ShowPerson=false,Ambient=false};
        var file=Path.Combine(oldPath,"settings.json");
        File.WriteAllText(file,JsonSerializer.Serialize(prior));
        var model=new WeatherViewModel(oldPath);
        var prefs=model.Prefs;
        Check(prefs.Current==saved && model.Target==saved && prefs.Stars.Count==2 && prefs.Stars[1].DistrictCode=="420106","lost district ID and duplicate stars");
        Check(prefs.Theme==ElementTheme.Dark && prefs.Fahrenheit && !prefs.AutoRefresh && !prefs.ShowPerson &&
            prefs.Quality==MotionQuality.Light && prefs.Illumination==LightQuality.Standard,"legacy defaults");
        prefs.Illumination=LightQuality.Detail;
        Check(model.Save(),"save isolated settings");
        model=new WeatherViewModel(oldPath);
        Check(model.Prefs.Illumination==LightQuality.Detail && model.Target==saved && model.Favorite,"restart preferences");
        File.WriteAllText(file,"{\"Quality\":932,\"Illumination\":531,\"Theme\":432}");
        var invalid=new WeatherViewModel(oldPath).Prefs;
        Check(invalid.Quality==MotionQuality.Standard && invalid.Illumination==LightQuality.Standard && invalid.Theme==ElementTheme.Default,"unknown enum");
        File.WriteAllText(file,"{");
        Check(new WeatherViewModel(oldPath).Target==WeatherService.Wuhan,"broken preferences");
        Check(_atmosphere.DrawErrors==0,"no drawing faults");
        Probe.Write($"PASS faults {tests} checks");
    }
}
#endif
