using Oblivious.Core;
using System.Runtime.InteropServices;

namespace Oblivious;

/// <summary>Short WinMM buffers keep the sound local. No system volume or device settings are changed.</summary>
internal sealed class Soundscape : IDisposable
{
    public event Action? Failed;
#if VERIFY
    public int Submitted {get;private set;}
    public bool Active {get {lock(gate) return worker!=null;}}
#endif
    private readonly object gate=new();
    private readonly NatureAudio synth=new();
    private SceneWeather state;
    private bool enabled, disposed;
    private Task? worker;
    private const int Frames=NatureAudio.Rate/50, Channels=2, Bytes=Frames*Channels*2, Count=3;

    public void Update(SceneWeather value,bool allow)
    {
        lock(gate)
        {
            if (disposed) return;
            state=value; enabled=allow;
            if (enabled && worker==null) worker=Task.Run(Play);
        }
    }
    private void Play()
    {
        bool failed=false;
        try
        {
            using var done=new AutoResetEvent(false);
            var info=new Format { Tag=1, ChannelCount=Channels, Rate=NatureAudio.Rate, Bits=16, Align=4, Average=4*NatureAudio.Rate };
            Check(waveOutOpen(out nint device,uint.MaxValue,ref info,done.SafeWaitHandle.DangerousGetHandle(),0,0x50000));
            int size=Marshal.SizeOf<Header>();
            var slots=new nint[Count];
            int prepared=0;
            try
            {
                for(int i=0;i<Count;i++)
                {
                    slots[i]=Marshal.AllocHGlobal(size+Bytes);
                    var h=new Header { Buffer=slots[i]+size, Length=Bytes };
                    Marshal.StructureToPtr(h,slots[i],false);
                    Check(waveOutPrepareHeader(device,slots[i],size));
                    prepared++;
                }
                var block=new short[Frames*Channels];
                int seq=0,faded=0;
                while(true)
                {
                    var slot=slots[seq%Count];
                    if (seq>=Count && (Marshal.PtrToStructure<Header>(slot).Flags&1)==0)
                    {
                        if(!done.WaitOne(500)) throw new IOException("Audio queue timed out.");
                        continue;
                    }
                    SceneWeather conditions;bool on;
                    lock(gate)
                    {
                        if(disposed) break;
                        conditions=state; on=enabled;
                    }
                    faded=on?0:faded+1;
                    if(faded>9) break;
                    synth.Render(block,conditions,on);
#if VERIFY
                    // Exercise the real output queue without producing any audible test signal.
                    Array.Clear(block);
                    Submitted++;
#endif
                    Marshal.Copy(block,0,slot+size,block.Length);
                    Check(waveOutWrite(device,slot,size));
                    seq++;
                }
            }
            finally
            {
                waveOutReset(device);
                for(int i=0;i<slots.Length;i++)
                {
                    if(slots[i]==0) continue;
                    if(i<prepared && waveOutUnprepareHeader(device,slots[i],size)!=0) continue;
                    Marshal.FreeHGlobal(slots[i]);
                }
                waveOutClose(device);
            }
        }
        catch(Exception ex) when (ex is IOException or DllNotFoundException or EntryPointNotFoundException)
        { failed=true; }
        finally
        {
            lock(gate)
            {
                worker=null;
                if(failed) enabled=false;
                if(!disposed && enabled) worker=Task.Run(Play);
                if(!disposed && failed) Failed?.Invoke();
            }
        }
    }
    private static void Check(uint code)
    {
        if(code!=0) throw new IOException("WinMM "+code);
    }
    public void Dispose()
    {
        Task? active;
        lock(gate) { disposed=true; enabled=false; active=worker; }
        active?.Wait(600);
    }
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    private struct Format
    {
        public ushort Tag,ChannelCount;
        public uint Rate,Average;
        public ushort Align,Bits,Extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Header
    {
        public nint Buffer;
        public uint Length,Recorded;
        public nuint User;
        public uint Flags,Loops;
        public nint Next;
        public nuint Reserved;
    }
    [DllImport("winmm.dll")] private static extern uint waveOutOpen(out nint device,uint id,ref Format fmt,nint callback,nint instance,uint flags);
    [DllImport("winmm.dll")] private static extern uint waveOutPrepareHeader(nint h,nint p,int size);
    [DllImport("winmm.dll")] private static extern uint waveOutUnprepareHeader(nint h,nint p,int size);
    [DllImport("winmm.dll")] private static extern uint waveOutWrite(nint h,nint p,int size);
    [DllImport("winmm.dll")] private static extern uint waveOutReset(nint h);
    [DllImport("winmm.dll")] private static extern uint waveOutClose(nint h);
}
