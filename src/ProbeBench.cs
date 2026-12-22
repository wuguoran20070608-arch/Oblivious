#if VERIFY
using System.Diagnostics;
using System.Globalization;
using Oblivious.Core;

namespace Oblivious;

// Copy this verifier and its timing hooks into a scratch build of the previous
// version when comparing versions. Each cohort uses the same client area,
// public place IDs, stable weather intervals and compositor settings.
public sealed partial class MainWindow
{
    private async Task Bench32(bool stress, Action<int,int> resize)
    {
        _vm.Prefs.AutoRefresh=false;
        _vm.Prefs.ShowPerson=true;
        _vm.Prefs.Quality=MotionQuality.Standard;
        if(_expanded)ToggleExpansion();
        resize(1180,696);
        SetPreview("day");
        await Task.Delay(450);
        Hero.Height=235;
        await Task.Delay(350);
        if(!_atmosphere.Ready || !_atmosphere.Running || Hero.ActualWidth!=1132 || Hero.ActualHeight!=235)
            throw new InvalidOperationException($"Renderer {Hero.ActualWidth}x{Hero.ActualHeight}, {_atmosphere.Error}");
        using var process=Process.GetCurrentProcess();
        using var gpu=new EngineCounters();
        using var dedicated=new EngineCounters(@"\GPU Process Memory(*)\Dedicated Usage");
        using var shared=new EngineCounters(@"\GPU Process Memory(*)\Shared Usage");
        string version=typeof(MainWindow).Assembly.GetName().Version!.ToString();
        Probe.Write($"Benchmark {version} PID {process.Id}, scale {Root.XamlRoot.RasterizationScale}, {Environment.ProcessorCount} logical CPUs, {DateTimeOffset.Now:O}");
        var stats=Path.Combine(Probe.Dir,"bench.csv");
        File.WriteAllText(stats,"version,step,code,weather,wait_commit_ms,wait_stable_ms,frames,seconds,cpu_pct,gpu_engine_pct,dedicated_MiB,shared_MiB,working_MiB,private_MiB,managed_MiB,handles,gc2,draw_errors\n");
        using var trace=new StreamWriter(Path.Combine(Probe.Dir,"timings.csv"));
        trace.WriteLine("step,code,weather,gap_ms,draw_ms");
        async Task<(double first,double complete)> ShowAsync(PlaceEntry e,string key)
        {
            long start=Stopwatch.GetTimestamp();
            _samplePlace=e.City;
            SetPreview(key);
            for(int i=0;i<600 && (_isDecoding || _committed.Landscape?.Code!=e.Code || _committed.Key!=key);i++)await Task.Delay(6);
            double first=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            for(int i=0;i<600 && _atmosphere.Blend.InFlight;i++)await Task.Delay(8);
            if(_isDecoding || _committed.Landscape?.Code!=e.Code || _committed.Key!=key ||
                _atmosphere.Blend.InFlight || _photos.Count(p=>p.ImageSource!=null)!=1 || !_atmosphere.Ready || _atmosphere.DrawErrors>0)
                throw new Exception($"Unstable {e.Code} {key} {_atmosphere.Error}");
            return (first,Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        PlaceEntry Get(string code)=>PlaceIndex.All.Single(p=>p.Code==code);
        var sites=new[]{"420111","420106","420116"}.Select(Get).ToArray();
        string[] weather=["day","rain","night"];
        for(int i=0;i<3;i++){await ShowAsync(sites[i],weather[i]);await Task.Delay(310);}
        static double MiB(double n)=>n<0?-1:n/1048576;
        void Record(int step,PlaceEntry place,string key,double first,double complete,int frames,double seconds,double cpu)
        {
            double utilization=gpu.Get(),video=MiB(dedicated.Get()),share=MiB(shared.Get());
            process.Refresh();
            var line=FormattableString.Invariant($"{version},{step},{place.Code},{key},{first:F2},{complete:F2},{frames},{seconds:F3},{cpu:F3},{utilization:F3},{video:F2},{share:F2},{MiB(process.WorkingSet64):F2},{MiB(process.PrivateMemorySize64):F2},{MiB(GC.GetTotalMemory(false)):F2},{process.HandleCount},{GC.CollectionCount(2)},{_atmosphere.DrawErrors}");
            File.AppendAllText(stats,line+"\n");
            Probe.Write(line);
        }
        if(stress)
        {
            int step=0;
            var all=PlaceIndex.All.OrderBy(e=>e.Code).ToArray();
            using var latency=new StreamWriter(Path.Combine(Probe.Dir,"switches.csv"));
            latency.WriteLine("step,code,weather,commit_ms,settled_ms,active_layers");
            for(int pass=0;pass<4;pass++)
            {
                // Repeat the same tour. Log natural high-water marks and a separate
                // idle checkpoint after collection, without forcing GC during playback.
                foreach(var e in all)
                {
                    var key=Scenes[step%all.Length%Scenes.Length].Key;
                    var t=await ShowAsync(e,key);
                    latency.WriteLine(FormattableString.Invariant($"{step},{e.Code},{key},{t.first:F2},{t.complete:F2},{_photos.Count(p=>p.ImageSource!=null)}"));
                    step++;
                    if(step%28==0)Record(step,e,key,t.first,t.complete,0,0,-1);
                }
                latency.Flush();
                var last=all[^1];
                await Task.Delay(1050);
                GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
                await Task.Delay(1000);
                Record(step,last,"idle",0,0,0,0,-1);
            }
            Probe.Write($"PASS stress {step} changes, {_atmosphere.Frames} frames, {_atmosphere.DrawErrors} errors");
            return;
        }
        int batch=0;
        var samples=new List<(double gap,double draw)>(400);
        for(int round=0;round<2;round++)
        foreach(var key in weather)
        foreach(var e in sites)
        {
            var t=await ShowAsync(e,key);
            await Task.Delay(700);
            _=gpu.Get();_=dedicated.Get();_=shared.Get();
            samples.Clear();
            process.Refresh();
            var cpu0=process.TotalProcessorTime;
            long start=Stopwatch.GetTimestamp();
            _atmosphere.DrawSample=(gap,draw)=>samples.Add((gap,draw));
            await Task.Delay(3250);
            _atmosphere.DrawSample=null;
            double sec=Stopwatch.GetElapsedTime(start).TotalSeconds;
            process.Refresh();
            var cpu=(process.TotalProcessorTime-cpu0).TotalSeconds/sec/Environment.ProcessorCount*100;
            if(samples.Count<60)throw new Exception($"Too few frames {e.Code} {key}");
            batch++;
            Record(batch,e,key,t.first,t.complete,samples.Count,sec,cpu);
            foreach(var f in samples)
                trace.WriteLine(FormattableString.Invariant($"{batch},{e.Code},{key},{f.gap:F4},{f.draw:F4}"));
            trace.Flush();
        }
        Probe.Write($"PASS bench {batch} stable samples, {_atmosphere.Frames} frames, {_atmosphere.DrawErrors} errors");
    }
}
#endif
