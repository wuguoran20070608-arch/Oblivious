#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Security.Cryptography;

namespace Oblivious;

// Read-only. Keep the maximum for this process, never sum engines or include DWM.
internal sealed class EngineCounters : IDisposable
{
    private nint query,counter;
    private readonly string prefix=$"pid_{Environment.ProcessId}_";
    [DllImport("pdh.dll")] static extern uint PdhOpenQueryW(nint dataSource,nint ctx,out nint query);
    [DllImport("pdh.dll",CharSet=CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(nint query,string path,nint ctx,out nint counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(nint counter,uint fmt,ref uint length,out uint count,nint buf);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(nint query);
    [StructLayout(LayoutKind.Sequential)] private struct Item { public nint name; public uint status; public double value; }
    public EngineCounters(string path=@"\GPU Engine(*)\Utilization Percentage")
    {
        if(PdhOpenQueryW(0,0,out query)!=0) return;
        if(PdhAddEnglishCounterW(query,path,0,out counter)!=0)return;
        PdhCollectQueryData(query);
    }
    public double Get()
    {
        if(counter==0 || PdhCollectQueryData(query)!=0) return -1;
        uint bytes=0;
        PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out _,0);
        if (bytes<1 || bytes>16*1024*1024) return -1;
        var mem=Marshal.AllocHGlobal((int)bytes);
        try
        {
            if (PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out uint count,mem)!=0) return -1;
            double peak=-1;
            int width=Marshal.SizeOf<Item>();
            for(int i=0;i<count;i++)
            {
                var item=Marshal.PtrToStructure<Item>(mem+i*width);
                if(item.status>1 || item.name==0) continue;
                string? name=Marshal.PtrToStringUni(item.name,prefix.Length);
                if(name==prefix) peak=Math.Max(peak,item.value);
            }
            return peak;
        }
        finally { Marshal.FreeHGlobal(mem); }
    }
    public void Dispose() { if(query!=0) PdhCloseQuery(query); query=0; }
}

public sealed partial class MainWindow
{
    private async Task Profile(bool full)
    {
        using var p=Process.GetCurrentProcess();
        using var counters=new EngineCounters();
        var trace=Path.Combine(Probe.Dir,"stats.csv");
        File.WriteAllText(trace,"sec,mode,scene,width,height,frames,fps,draw_ms,cpu_pct,gpu_peak_engine_pct,working_MiB,private_MiB,managed_MiB,handles,gc2,draw_errors,sim_t\n");
        Probe.Write($"Profile start {DateTimeOffset.Now:O} PID {p.Id}, logical CPU {Environment.ProcessorCount}, scale {Root.XamlRoot.RasterizationScale}");
        _vm.Prefs.AutoRefresh=false;
        _vm.Prefs.ShowPerson=true;
        _vm.Prefs.Quality=MotionQuality.Standard;
        foreach(var (key,_) in Scenes) {SetPreview(key);await Task.Delay(full?800:250);}
        SetPreview("day"); HeatSlider.Value=22; SpeedSlider.Value=13; DirectionSlider.Value=90;
        await Task.Delay(1100);
        if(!_atmosphere.Running || !_atmosphere.Ready) throw new Exception("Renderer not running "+_atmosphere.Error);
        var gaps=Path.Combine(Probe.Dir,"intervals.csv");
        using var framesOut=new StreamWriter(gaps,false);
        framesOut.WriteLine("sec,mode,scene,gap_ms,weather_transition,expansion");
        var clock=Stopwatch.StartNew();
        _atmosphere.FrameSample=(ms,quality,key,transition)=>
        {
            framesOut.WriteLine(FormattableString.Invariant($"{clock.Elapsed.TotalSeconds:F4},{quality},{key},{ms:F3},{(transition?1:0)},{(_zooming?1:0)}"));
        };
        int segments=full?362:12;
        double interval=full?5:2;
        int group=-1, samples=0, switches=0;
        var hashes=new HashSet<string>();
        var shot=new RenderTargetBitmap();
        var cpu0=p.TotalProcessorTime;
        int frames0=_atmosphere.Frames;
        double draw0=_atmosphere.CpuDrawMilliseconds,started=clock.Elapsed.TotalSeconds;
        _=counters.Get();
        for(int i=0;i<segments;i++)
        {
            // One completely undisturbed minute. Then repeatedly vary weather and render quality.
            int block=full?(i<14?-1:(i-14)/4):i/2;
            if (block!=group)
            {
                group=block;
                int ix=group%10;
                _vm.Prefs.Quality=(group+group/10)%2==0?MotionQuality.Standard:MotionQuality.Light;
                SetPreview(Scenes[ix].Key);
                if (group%3==0) DirectionSlider.Value=270;
                if(group%5==0) SpeedSlider.Value=45;
                if(full && group%20==0) ToggleExpansion();
                switches++;
            }
            double remaining=(i+1)*interval-clock.Elapsed.TotalSeconds;
            if(remaining>0) await Task.Delay(TimeSpan.FromSeconds(remaining));
            p.Refresh();
            double now=clock.Elapsed.TotalSeconds,dt=now-started;
            var cpu=p.TotalProcessorTime;
            double used=(cpu-cpu0).TotalSeconds/dt/Environment.ProcessorCount*100;
            int frames=_atmosphere.Frames;
            double draw=_atmosphere.CpuDrawMilliseconds;
            var gpu=counters.Get();
            var line=FormattableString.Invariant($"{now:F3},{Quality},{_scene},{Hero.ActualWidth},{Hero.ActualHeight},{frames-frames0},{(frames-frames0)/dt:F2},{(draw-draw0)/Math.Max(1,frames-frames0):F3},{used:F3},{gpu:F4},{p.WorkingSet64/1048576d:F2},{p.PrivateMemorySize64/1048576d:F2},{GC.GetTotalMemory(false)/1048576d:F2},{p.HandleCount},{GC.CollectionCount(2)},{_atmosphere.DrawErrors},{_atmosphere.SimTime:F3}");
            File.AppendAllText(trace,line+"\n");
            if(i%12==0 || !full)Probe.Write(line);
            if(i<14 && full)
            {
                await shot.RenderAsync(Hero,260,60);
                var bytes=(await shot.GetPixelsAsync()).ToArray();
                hashes.Add(Convert.ToHexString(SHA256.HashData(bytes)));
                samples++;
            }
            if(_atmosphere.DrawErrors!=0 || !_atmosphere.Ready || !_atmosphere.Running || frames==frames0)
                throw new Exception("No frames or errors: "+_atmosphere.Error);
            cpu0=cpu; frames0=frames; draw0=draw; started=now;
        }
        _atmosphere.FrameSample=null;
        framesOut.Flush();
        _vm.Prefs.Quality=MotionQuality.Still; AnimateScene();
        await Task.Delay(500);
        int frozen=_atmosphere.Frames;
        await Task.Delay(1200);
        if (frozen!=_atmosphere.Frames || _atmosphere.Running) throw new Exception("Static mode");
        _vm.Prefs.Quality=MotionQuality.Standard; SetPreview(null);
        await Task.Delay(1000);
        if(!_atmosphere.Ready || !_atmosphere.Running || _atmosphere.Frames<=frozen) throw new Exception("Resume");
        Probe.Write($"PASS profile {DateTimeOffset.Now:O} {clock.Elapsed.TotalSeconds:F2}s, switches {switches}, unique samples: {hashes.Count}/{samples}, {frozen} draws; static, resume ok");
    }
}
#endif
