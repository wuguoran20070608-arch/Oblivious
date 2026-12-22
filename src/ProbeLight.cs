#if VERIFY
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async Task Lights32(PlaceEntry[] places,Func<PlaceEntry,string,Task> ready,Func<string,bool,Task<uint>> capture)
    {
        using var table=new StreamWriter(Path.Combine(Probe.Dir,"lamp.csv"));
        table.WriteLine("code,path,style,source_px,reflection_px,columns,peak,foot_nearby");
        int paths=0,inactive=0,total=0;
        foreach(var p in places)
        {
            PlaceLighting.SoloLight=null;
            _samplePlace=p.City;
            SetPreview("night");
            await ready(p,"night");
            var stage=Stage.Layout((float)Hero.ActualWidth,(float)Hero.ActualHeight,_committed,
                _atmosphere.ClearWidth,_atmosphere.HeaderHeight);
            var view=ArtFrame.Fit(stage.W,stage.H,p);
            float foot=stage.PersonHeight>0?view.U(stage.FootX)*SurfaceData.W:-100;
            var whole=_committed.Surface!;
            async Task SetLight(int? index,int minute,string name)
            {
                PlaceLighting.SoloLight=index;
                _conditions=_conditions with {WallTime=new DateTime(2026,5,15,0,minute,0)};
                RequestScene();await ready(p,"night");
                await capture(p.Code+"-circuit-"+name,false);
                if(_committed.WallTime.Minute!=minute || _committed.Surface==null)throw new InvalidOperationException("stale light view");
            }
            void Record(int index,SurfaceData m)
            {
                int columns=0;
                float peak=0,local=0;
                for(int k=0;k<SurfaceData.W;k++)
                {
                    float power=m.Emitter[k];
                    if(power>0)columns++;
                    peak=Math.Max(peak,power);
                    float proximity=Math.Max(0,1-Math.Abs(k-foot)/54);
                    local=Math.Max(local,power*proximity);
                }
                if(m.Escapes!=0 || m.EmitterPixels==0 && (m.ReflectionPixels>0 || columns!=0) ||
                    m.ReflectionPixels!=0 && !m.HasWater || m.EmitterPixels>0 && peak<=0)
                    throw new InvalidDataException($"{p.Code} lamp {index}, {m.EmitterPixels} rays, {m.ReflectionPixels} reflections");
                var style=index<0?"":m.Plan.Lamps[0][0].ToString("F0");
                table.WriteLine(FormattableString.Invariant($"{p.Code},{index},{style},{m.EmitterPixels},{m.ReflectionPixels},{columns},{peak:F5},{local:F5}"));
            }
            Record(-2,whole);
            int selected=-1;
            long best=-1;
            var pathsHere=p.Plan!.Lamps;
            try
            {
                for(int i=0;i<pathsHere.Length;i++)
                {
                    PlaceLighting.SoloLight=i;
                    var item=await PlaceLighting.LoadAsync(p,_conditions,CancellationToken.None);
                    var m=item.Surface!;
                    Record(i,m);
                    if(m.EmitterPixels==0)inactive++;
                    long value=m.ReflectionPixels*4L+m.EmitterPixels;
                    if(value>best){best=value;selected=i;}
                    paths++;
                }
                if(selected>=0)
                {
                    await SetLight(selected,1,"single");
                    await SetLight(-1,2,"off");
                    var off=_committed.Surface!;
                    Record(-1,off);
                    if(off.EmitterPixels!=0 || off.ReflectionPixels!=0 || off.Radiance.Any(v=>v.LengthSquared()>.00001f) ||
                        off.Tint.Any(v=>v.LengthSquared()>.00001f))throw new InvalidDataException("Residual glow "+p.Code);
                    await SetLight(null,3,"all");
                    if(_committed.Surface!.EmitterPixels!=whole.EmitterPixels ||
                        _committed.Surface.ReflectionPixels!=whole.ReflectionPixels)
                        throw new InvalidDataException("Circuit restore "+p.Code);
                }
                else if(whole.EmitterPixels!=0 || whole.ReflectionPixels!=0)
                    throw new InvalidDataException("Unregistered light "+p.Code);
            }
            finally { PlaceLighting.SoloLight=null; }
            total++;
            table.Flush();
            Probe.Write($"lamps {p.Code} paths={pathsHere.Length} solo={selected} inactive={inactive}");
        }
        if(_atmosphere.DrawErrors!=0)throw new InvalidDataException("drawing errors");
        Probe.Write($"PASS lights32 {total} scenes, {paths} paths, {inactive} fully masked, 0 residuals");
    }

    private async Task Dawn32(PlaceEntry[] places,Func<PlaceEntry,string,Task> ready,Func<string,bool,Task<uint>> capture)
    {
        using var table=new StreamWriter(Path.Combine(Probe.Dir,"sun.csv"));
        table.WriteLine("code,date,hour,angle,side,forward,altitude_sine,direct,weather,stars,lamps,shade_cells,errors");
        int frames=0;
        foreach(var p in places)
        {
            _samplePlace=p.City;
            foreach(int hour in new[]{5,6,7,8,12,16,17,18,19,20})
            {
                string key=hour switch {5 or 20=>"night",6 or 18 or 19=>"dusk",_=>"day"};
                SetPreview(key);
                _conditions=SceneWeather.Demo(key) with {Landscape=p,IsDay=hour>=6 && hour<19,Morning=hour<12,
                    WallTime=new DateTime(2026,4,15,hour,0,0)};
                _attire=Outfit.Choose(_conditions);
                RequestScene();await ready(p,key);
                ShowWornClothes();
                Condition.Text=(key=="dusk"?(hour<12?"朝霞":"晚霞"):_conditions.Name)+$" {hour:00}:00";
                var label=$"solar-{hour:00}";
                await capture(p.Code+"-"+label,false);
                var m=_atmosphere.Measurements;
                var map=_committed.Surface!;
                var light=SunLight.For(_committed);
                int errors=m.Escapes+map.Escapes;
                int cells=map.LeafShade?.Count(v=>v!=0)??0;
                if(_committed.WallTime.Hour!=hour || p.Plan!.Bearing<0 && (light.Side!=0 || light.Forward!=0) ||
                    key=="day" && (map.EmitterPixels!=0 || m.Stars!=0) ||
                    (light.Elevation<-.05f || key=="night") && light.Direct!=0 ||
                    Math.Abs(light.Forward)>1.001f || Math.Abs(light.Side)>1.001f)errors++;
                errors+=await AuditVisible(p,key,label,map,map.Plan.Contacts.Length>0,m.Stars,m.Ripples);
                table.WriteLine(FormattableString.Invariant($"{p.Code},2026-04-15,{hour},{map.Plan.Bearing},{light.Side:F4},{light.Forward:F4},{light.Elevation:F4},{light.Direct:F4},{key},{m.Stars},{map.EmitterPixels},{cells},{errors}"));
                if(errors!=0 || _atmosphere.DrawErrors!=0)throw new InvalidDataException($"Solar trial failed {p.Code} {hour}");
                frames++;
            }
            table.Flush();
            Probe.Write("solar "+p.Code);
        }
        Probe.Write($"PASS dawn32 {frames} simulated local times, {places.Length} scenes");
    }
}
#endif
