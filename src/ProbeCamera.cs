#if VERIFY
using Microsoft.UI.Xaml.Controls;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async Task Camera32(PlaceEntry[] places,Func<PlaceEntry,string,Task> ready,
        Func<string,bool,Task<uint>> capture,Func<int,int,bool,Task> resize)
    {
        int n=0;
        foreach(var (w,h,full) in new[]{(500,816,true),(720,790,false),(1760,914,false),(1180,758,true)})
        {
            await resize(w,h,full);
            foreach(var p in places)
            {
                _samplePlace=p.City;
                foreach(var key in new[]{"day","night"})
                {
                    SetPreview(key);
                    await ready(p,key);
                    _atmosphere.Redraw();
                    await capture($"{p.Code}-{w}-{key}",true);n++;
                    if(_atmosphere.Measurements.Escapes!=0)throw new Exception($"Bounds {p.Code} {w} {key}");
                }
            }
        }
        foreach(var p in places)
        {
            _samplePlace=p.City;
            SetPreview("night");
            await ready(p,"night");
            foreach(var scale in new[]{1.0f,1.25f,1.5f,2.0f})
            {
                _atmosphere.SurfaceScale=scale;
                _atmosphere.Redraw();
                if(Math.Abs(_atmosphere.SurfaceSize.Width-Hero.ActualWidth*scale)>2)throw new Exception("DPI size");
                await capture($"{p.Code}-dpi-{scale*100}",true);n++;
            }
            _atmosphere.SurfaceScale=null;
            foreach(var light in Enum.GetValues<LightQuality>())
            {
                _vm.Prefs.Illumination=light;AnimateScene();await ready(p,"night");
                await capture($"{p.Code}-lights-{light}",true);n++;
            }
            _vm.Prefs.Illumination=LightQuality.Standard;
            foreach(var (key,day,morning) in new[]{("dusk",true,true),("cloudnight",false,false),("rain",false,false),("snow",false,false)})
            {
                SetPreview(key);
                _conditions=SceneWeather.Demo(key) with {Landscape=p,IsDay=day,Morning=morning,OpaqueCloud=key=="cloudnight"};
                _attire=Outfit.Choose(_conditions);
                RequestScene();await ready(p,key);
                ShowWornClothes();
                Condition.Text=key switch {"dusk"=>"朝霞","cloudnight"=>"阴夜","rain"=>"夜雨",_=>"夜雪"};
                if(key=="cloudnight")ConditionIcon.Source=Picture("Weather/cloud");
                await capture($"{p.Code}-extra-{key}",true);n++;
                if(_atmosphere.Measurements.Stars!=0)throw new Exception("Stars through cloud");
            }
        }
        Probe.Write($"PASS camera32 {n} frames {places.Length} places, {_atmosphere.DrawErrors} errors");
    }

    private async Task Motion32(PlaceEntry[] places,Func<PlaceEntry,string,Task> ready,
        Func<string,bool,Task<uint>> capture,Func<int,int,bool,Task> resize)
    {
        int n=0;
        await resize(1180,725,false);
        _vm.Prefs.Quality=MotionQuality.Standard;
        foreach(var place in places)
        {
            _samplePlace=place.City;
            SetPreview("night");await ready(place,"night");
            if(!_atmosphere.Running)throw new Exception("Motion unavailable");
            foreach(bool expand in new[]{true,false})
            {
                _holdZoom=0;ToggleExpansion();
                await Task.Delay(125);
                for(int k=0;k<=4;k++)
                {
                    _holdZoom=k/4d;_atmosphere.Redraw();
                    await Task.Delay(34);
                    await capture($"{place.Code}-zoom-{(expand?"in":"out")}-{k}",true);
                    var m=_atmosphere.Measurements;
                    if(m.Escapes>0 || _atmosphere.DrawErrors>0)
                        throw new Exception($"Motion {place.Code} {k} outside={m.Escapes} {_atmosphere.Error}");
                    n++;
                }
                _holdZoom=-1;
                await ready(place,"night");
            }
            Probe.Write("zoom "+place.Code);
        }
        _slowDecode=140;
        for(int i=0;i<places.Length;i++)
        {
            _samplePlace=places[i].City;SetPreview(i%2==0?"day":"rain");
            await Task.Delay(18);
        }
        _slowDecode=0;
        _samplePlace=places[0].City;SetPreview("cloud");await ready(places[0],"cloud");
        _vm.Prefs.Quality=MotionQuality.Still;AnimateScene();
        if(_atmosphere.Running)throw new Exception("Still mode running");
        _vm.Prefs.Quality=MotionQuality.Standard;AnimateScene();
        if(!_atmosphere.Running || _atmosphere.DrawErrors!=0)throw new Exception("Resume error");
        Probe.Write($"PASS motion32 {n} zoom samples, rapid switch and resume");
    }
}
#endif
