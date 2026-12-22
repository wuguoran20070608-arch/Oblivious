#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Numerics;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async Task Quality32(PlaceEntry[] places,string[] cases,Func<PlaceEntry,string,Task> ready,
        Func<string,bool,Task<uint>> capture)
    {
        int count=0,errors=0;
        using var output=new StreamWriter(Path.Combine(Probe.Dir,"quality.csv"));
        output.WriteLine("code,weather,motion,lighting,traveler,foot_x,foot_y,height,stars,ripples,source_pixels,reflected_pixels,hash,outside");
        foreach(var p in places)
        {
            _samplePlace=p.City;
            foreach(string key in cases)
            {
                int? originalEmissions=null;
                Stage? originalStage=null;
                foreach(var light in Enum.GetValues<LightQuality>())
                {
                    _vm.Prefs.Quality=MotionQuality.Still;
                    _vm.Prefs.Illumination=light;
                    SetPreview(key);
                    await ready(p,key);
                    int[]? sources=null;
                    foreach(var motion in new[]{MotionQuality.Standard,MotionQuality.Light,MotionQuality.Still})
                    {
                        _vm.Prefs.Quality=motion;AnimateScene();await ready(p,key);
                        Root.UpdateLayout();ArrangeBackdrop();PlaceTraveler();
                        var stamp="quality-"+motion+"-"+light;
                        uint hash=await capture(p.Code+"-"+key+"-"+stamp,false);
                        var m=_atmosphere.Measurements;
                        var terrain=_committed.Surface!;
                        var stage=Stage.Layout((float)Hero.ActualWidth,(float)Hero.ActualHeight,_committed,
                            _atmosphere.ClearWidth,_atmosphere.HeaderHeight);
                        bool person=stage.PersonHeight>0;
                        originalEmissions??=terrain.EmitterPixels;
                        originalStage??=stage;
                        sources??=[terrain.EmitterPixels,terrain.ReflectionPixels];
                        int error=m.Escapes+terrain.Escapes;
                        if(_committed.Illumination!=light || _atmosphere.Running!=(motion!=MotionQuality.Still) ||
                            m.People!=(person?1:0) || person!=(TravelerTarget.Visibility==Visibility.Visible) ||
                            originalStage.Value!=stage || originalEmissions!=terrain.EmitterPixels ||
                            sources[0]!=terrain.EmitterPixels || sources[1]!=terrain.ReflectionPixels ||
                            m.Stars!=0 && key is not ("night" or "cloudnight"))error++;
                        error+=await AuditVisible(p,key,stamp,terrain,person,m.Stars,m.Ripples);
                        if(error>0)
                        {
                            errors++;
                            Probe.Write($"FAIL {p.Code}-{key}-{stamp} outside={error} {_atmosphere.Error}");
                        }
                        output.WriteLine(FormattableString.Invariant($"{p.Code},{key},{motion},{light},{m.People},{stage.FootX:F1},{stage.FootY:F1},{stage.PersonHeight:F1},{m.Stars},{m.Ripples},{terrain.EmitterPixels},{terrain.ReflectionPixels},{hash:X8},{error}"));
                        count++;
                    }
                }
            }
            output.Flush();
            Probe.Write($"quality {p.Code} {count} frames {errors} errors");
        }
        if(errors+_atmosphere.DrawErrors>0)throw new InvalidDataException($"{errors} quality failures, {_atmosphere.DrawErrors} draws");
        Probe.Write($"PASS quality32 {count} views, lighting and motion independent");
    }

    private async Task Switch32(PlaceEntry[] places,Func<PlaceEntry,string,Task> ready,Func<string,bool,Task<uint>> capture)
    {
        int n=0,errors=0;
        using var output=new StreamWriter(Path.Combine(Probe.Dir,"transitions.csv"));
        output.WriteLine("from_code,from_weather,to_code,to_weather,progress,weight,traveler,active_images,draw_errors,violations,hash");
        _samplePlace=places[^1].City;
        SetPreview("night");await ready(places[^1],"night");
        _vm.Prefs.Quality=MotionQuality.Standard;
        AnimateScene();
        foreach(var p in places)
        {
            foreach(string key in new[]{"night","day","night"})
            {
                var prev=_committed;
                if(prev.Key==key && prev.Landscape?.Code==p.Code)continue;
                _atmosphere.HoldFraction=0;
                _samplePlace=p.City;
                SetPreview(key);
                for(int i=0;i<200 && (_isDecoding || _committed.Key!=key || _committed.Landscape?.Code!=p.Code);i++)
                    await Task.Delay(20);
                var mix=_atmosphere.Blend;
                if(_isDecoding || !mix.InFlight || _committed.Surface?.Plan.Code!=p.Code)
                    throw new InvalidDataException($"Missing transition {p.Code}-{key}");
                for(int phase=0;phase<=4;phase++)
                {
                    _atmosphere.HoldFraction=phase==0?0:.25d;
                    _atmosphere.Redraw();
                    uint hash=await capture($"{p.Code}-{(prev.Landscape!.Code==p.Code?"sky":"place")}-{key}-{phase}",false);
                    var m=_atmosphere.Measurements;
                    float u=phase*.25f;
                    float normalized=u*u*(3-2*u);
                    float sum=0;
                    int violations=m.Escapes;
                    for(int i=0;i<mix.Count;i++)
                    {
                        float weight=mix.Weight(i);
                        sum+=weight;
                        if(weight<=.001f)continue;
                        var entry=mix.At(i);
                        var v=ArtFrame.Fit((float)Hero.ActualWidth,(float)Hero.ActualHeight,entry.Landscape);
                        var sheet=_photos[i].ImageSource as BitmapSource;
                        if(sheet==null || entry.Surface==null || entry.Surface.Plan.Code!=entry.Landscape?.Code ||
                            Math.Abs(_plates[i].Opacity-mix.Opacity(i))>.001f ||
                            Math.Abs(_art[i].Translation.X-v.Left)>.1 ||
                            Math.Abs(_art[i].Scale.X*Hero.ActualWidth-v.Width)>.1)violations++;
                    }
                    int images=_photos.Count(b=>b.ImageSource!=null);
                    var principal=phase<=1?prev:_committed;
                    bool expected=principal.Surface!.Plan.Contacts.Length>0 && (phase!=2 || prev.Landscape.Code==p.Code);
                    if(m.People!=(expected?1:0) || images!=(phase==4?1:2) ||
                        Math.Abs(mix.Weight(mix.Target)-normalized)>.003f || Math.Abs(sum-1)>.002f ||
                        phase==4 && Enumerable.Range(0,mix.Count).Any(i=>i!=mix.Target && mix.At(i).Surface!=null))
                        violations++;
                    if(violations>0)
                    {
                        Probe.Write($"FAIL blend {prev.Landscape.Code} {prev.Key} > {p.Code} {key} {phase} people={m.People}/{expected} frames={images}, bad={violations}");
                        errors++;
                    }
                    output.WriteLine(FormattableString.Invariant($"{prev.Landscape.Code},{prev.Key},{p.Code},{key},{phase*25},{mix.Weight(mix.Target):F4},{m.People},{images},{_atmosphere.DrawErrors},{violations},{hash:X8}"));
                    n++;
                }
                _atmosphere.HoldFraction=-1;
                await ready(p,key);
            }
            output.Flush();
            Probe.Write($"switch {p.Code} {n} frames {errors} errors");
        }
        if(errors!=0 || _atmosphere.DrawErrors!=0)throw new InvalidDataException($"Bad transitions {errors} {_atmosphere.Error}");
        Probe.Write($"PASS switch32 {n} phase checks, {places.Length} scenes, {_atmosphere.DrawErrors} draw errors");
    }
}
#endif
