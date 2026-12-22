using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.UI.Composition;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Oblivious.Core;
using System.Diagnostics;
using System.Numerics;
using Windows.Foundation;
using Microsoft.Graphics.DirectX;
using Windows.UI;

namespace Oblivious;

/// <summary>One WinUI composition visual. Alternate render resolutions share one brush without frame readback.</summary>
internal sealed class Atmosphere : IDisposable
{
    private readonly Canvas host;
    private readonly Compositor compositor;
    private readonly DispatcherQueueTimer timer;
    private readonly WindField wind = new();
    private readonly LandscapePainter painter = new();
    public SceneBlend Blend {get;}=new();
    public event Action<SceneBlend>? BlendChanged;
    public TravelerMotion Motion=>painter.Motion;
    public Outfit? PresentedOutfit {get;private set;}
    public event Action? OutfitChanged;
#if VERIFY
    public (int Stars,int Ripples,int Escapes,int People) Measurements=>
        (painter.DrawnStars,painter.WaterMarks,painter.Outside,painter.People);
    public byte[] DrawIds(int w,int h)=>painter.RasterizeMarks(w,h);
    public double HoldFraction=-1;
    public float? SurfaceScale;
    internal CompositionDrawingSurface? PresentedSurface => brush?.Surface as CompositionDrawingSurface;
    internal bool HasAlternate => alternate != null;
    public (int Width,int Height) SurfaceSize=>(pixelWidth,pixelHeight);
    public Action<double,MotionQuality,string,bool>? FrameSample;
    public Action<double,double>? DrawSample;
#endif
    public float ClearWidth {get;set;}
    public float HeaderHeight {get;set;}
    public Func<float,float,float>? Camera {get;set;}
    public void Redraw()=>Draw(false);
    private CanvasDevice? device;
    private CompositionGraphicsDevice? graphics;
    private CompositionDrawingSurface? surface, alternate;
    private (float Width,float Height,float Scale) viewport;
    private CompositionSurfaceBrush? brush;
    private SpriteVisual? sprite;
    private CanvasBitmap? bank, winter;
    private ColorMatrixEffect? tonemap;
    private SceneWeather input;
    private Outfit wardrobe;
    private bool configured, showPerson=true, disposed, loading, suspended;
    private int generation;
    private long previous;
    private bool synchronized;
    private long due;
    private int pixelWidth,pixelHeight;
    private MotionQuality quality;
    public int Frames {get;private set;}
    public double CpuDrawMilliseconds {get;private set;}
    public int DrawErrors {get;private set;}
    public string? Error {get;private set;}
    public bool Ready => Error==null && surface!=null && bank!=null && winter!=null && Frames>0;
    public bool Running => timer.IsRunning;
    public double SimTime => wind.Time;
    public Vector2 Velocity => wind.Wind;
    public event Action<string>? Failed;

    public Atmosphere(Canvas canvas)
    {
        host=canvas;
        compositor=ElementCompositionPreview.GetElementVisual(canvas).Compositor;
        host.SizeChanged+=Resized;
        timer=host.DispatcherQueue.CreateTimer();
        timer.Tick+=Tick;
        timer.IsRepeating=true;
    }

    public void Show(SceneWeather weather, Outfit clothes, MotionQuality mode, bool person, bool paused)
    {
        if (disposed) return;
        bool needsDraw=!configured || input!=weather || wardrobe!=clothes || showPerson!=person ||
            quality!=mode || suspended!=paused;
        if(!configured || showPerson!=person || paused!=suspended)painter.ResetPose();
        configured=true;
        input=weather; wardrobe=clothes; showPerson=person; quality=mode;
        suspended=paused;
        wind.Update(weather,mode==MotionQuality.Still);
        Blend.Set(weather,mode!=MotionQuality.Still && !paused && Ready);
        BlendChanged?.Invoke(Blend);
        if (!suspended && device==null && !loading && Error==null) InitDevice();
        if (needsDraw) { Draw(false); UpdateTimer(); }
    }

    private async void InitDevice()
    {
        if (disposed || loading) return;
        loading=true;
        int g=++generation;
        CanvasBitmap? land=null, snow=null;
        try
        {
            var d=CanvasDevice.GetSharedDevice();
            device=d;
            d.DeviceLost+=Lost;
            graphics=CanvasComposition.CreateCompositionGraphicsDevice(compositor,d);
            surface=CreateSurface(1,1);
            brush=compositor.CreateSurfaceBrush(surface);
            brush.Stretch=CompositionStretch.Fill;
            sprite=compositor.CreateSpriteVisual();
            sprite.RelativeSizeAdjustment=Vector2.One;
            sprite.Brush=brush;
            ElementCompositionPreview.SetElementChildVisual(host,sprite);
            string root=Path.Combine(AppContext.BaseDirectory,"Assets","Life");
            land=await CanvasBitmap.LoadAsync(d,Path.Combine(root,"bank.png"),96);
            if (disposed || g!=generation) return;
            snow=await CanvasBitmap.LoadAsync(d,Path.Combine(root,"winter.png"),96);
            if (disposed || g!=generation) return;
            bank=land; land=null;
            winter=snow; snow=null;
            tonemap=new ColorMatrixEffect { ClampOutput=true,CacheOutput=true };
            painter.Attach(d);
            Error=null;
            Draw(false);
            UpdateTimer();
        }
        catch (Exception ex) { if(!disposed && generation==g) Fail(ex); }
        finally { land?.Dispose(); snow?.Dispose(); if (generation==g) loading=false; }
    }

    private void Lost(CanvasDevice source,object args) =>
        host.DispatcherQueue.TryEnqueue(()=> { if(!disposed && device==source) ResetDevice(); });

    private void ResetDevice()
    {
        Release();
        if (!disposed && !suspended) InitDevice();
    }
    private void Fail(Exception ex)
    {
        DrawErrors++;
        Error=ex.ToString();
        Blend.Complete();BlendChanged?.Invoke(Blend);
        Release();
        Failed?.Invoke(Error);
    }
    private void Resized(object sender,SizeChangedEventArgs e)
    {
        if (!disposed) { Draw(false); UpdateTimer(); }
    }
    private void UpdateTimer()
    {
        if (disposed) return;
        bool play=quality!=MotionQuality.Still && !suspended && configured && bank!=null && surface!=null &&
            host.ActualWidth>2 && host.ActualHeight>2;
        bool compose=play && quality==MotionQuality.Standard;
        if(compose!=synchronized)Synchronize(compose);
        var step=TimeSpan.FromMilliseconds(synchronized ? 48:60.5);
        if (play)
        {
            if (timer.Interval!=step) timer.Interval=step;
            if (!timer.IsRunning) { previous=Stopwatch.GetTimestamp(); timer.Start(); }
        }
        else timer.Stop();
    }
    private void Synchronize(bool enabled)
    {
        if(synchronized==enabled)return;
        synchronized=enabled;
        due=0;
        if(enabled)Microsoft.UI.Xaml.Media.CompositionTarget.Rendering+=OnPresent;
        else Microsoft.UI.Xaml.Media.CompositionTarget.Rendering-=OnPresent;
    }
    private void OnPresent(object? sender,object args)
    {
        if(!synchronized || !Running || disposed)return;
        // Follow the compositor, with a 60 Hz budget even on high refresh displays.
        long now=Stopwatch.GetTimestamp(),period=Stopwatch.Frequency/60;
        if(now+period/6<due)return;
        due=now-due>period?now+period:due+period;
        Draw(true);
    }
    private void Tick(DispatcherQueueTimer sender,object args)
    {
        if(!synchronized)Draw(true);
        else if(Stopwatch.GetElapsedTime(previous).TotalMilliseconds>35)
        {
            due=Stopwatch.GetTimestamp()+Stopwatch.Frequency/60;
            Draw(true);
        }
    }
    private CompositionDrawingSurface CreateSurface(int width,int height) =>
        graphics!.CreateDrawingSurface(new Size(width,height),DirectXPixelFormat.B8G8R8A8UIntNormalized,
            DirectXAlphaMode.Premultiplied);

    private void Draw(bool update)
    {
        if (disposed || !configured || suspended || surface==null || bank==null || winter==null || tonemap==null ||
            host.ActualWidth<2 || host.ActualHeight<2) return;
        long start=Stopwatch.GetTimestamp();
        try
        {
            float w=(float)host.ActualWidth,h=(float)host.ActualHeight;
            float ratio=(float)(host.XamlRoot?.RasterizationScale ?? 1);
#if VERIFY
            ratio=SurfaceScale??ratio;
#endif
            float scale=quality==MotionQuality.Light ? Math.Min(1.12f,ratio) : Math.Min(2,ratio);
            int pw=(int)MathF.Ceiling(w*scale),ph=(int)MathF.Ceiling(h*scale);
            if (pw!=pixelWidth || ph!=pixelHeight)
            {
                // Light uses a smaller raster than Standard/Still on high-DPI displays.
                // Repeated Resize on the same surface retained GPU allocations on switches.
                // Only keep the other resolution for this exact viewport and scale.
                if (viewport==(w,h,ratio))
                {
                    var next=alternate??=CreateSurface(pw,ph);
                    brush!.Surface=next;
                    alternate=surface;
                    surface=next;
                }
                else
                {
                    alternate?.Dispose();
                    alternate=null;
                    CanvasComposition.Resize(surface,new Size(pw,ph));
                    viewport=(w,h,ratio);
                }
                pixelWidth=pw;pixelHeight=ph;
            }
            double dt=update ? Math.Min(.15,Stopwatch.GetElapsedTime(previous,start).TotalSeconds):0;
#if VERIFY
            double gap=update?Stopwatch.GetElapsedTime(previous,start).TotalMilliseconds:0;
            if(update && FrameSample!=null)FrameSample(gap,quality,input.Key,Blend.InFlight);
#endif
            if (update) previous=start;
            wind.Advance(dt);
            double blendStep=dt;
#if VERIFY
            if(HoldFraction>=0 && Blend.InFlight)
            {
                blendStep=.333*HoldFraction;
                HoldFraction=0;
            }
#endif
            if(Blend.Advance(blendStep))BlendChanged?.Invoke(Blend);
            using (var ds=CanvasComposition.CreateDrawingSession(surface))
            {
                ds.Clear(Color.FromArgb(0,0,0,0));
                ds.Transform=Matrix3x2.CreateScale(pw/w,ph/h);
                float visible=Camera?.Invoke(w,h)??h;
                painter.Render(ds,w,visible,input,wardrobe,wind,showPerson,quality,
                    input.Snow?winter:bank,tonemap,Blend,bank,winter,ClearWidth,HeaderHeight);
            }
            Frames++;
            double drawn=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            CpuDrawMilliseconds+=drawn;
#if VERIFY
            if(update && !Blend.InFlight)DrawSample?.Invoke(gap,drawn);
#endif
            Outfit? visibleClothes=painter.HasVisibleTraveler ? Motion.Wearing:null;
            if(visibleClothes!=PresentedOutfit)
            {
                PresentedOutfit=visibleClothes;
                OutfitChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            if(WeatherGraphics.ReportLoss(device,ex)) ResetDevice();
            else Fail(ex);
        }
    }
    private void Release()
    {
        ++generation; loading=false;
        Synchronize(false);
        timer.Stop();
        if(device!=null) device.DeviceLost-=Lost;
        if(sprite!=null) ElementCompositionPreview.SetElementChildVisual(host,null);
        painter.Release();
        tonemap?.Dispose(); tonemap=null;
        winter?.Dispose();winter=null;
        bank?.Dispose();bank=null;
        sprite?.Dispose();sprite=null;
        brush?.Dispose();brush=null;
        alternate?.Dispose();alternate=null;viewport=default;
        surface?.Dispose();surface=null;
        graphics?.Dispose();graphics=null;
        pixelWidth=pixelHeight=0;
        device=null; // The shared device belongs to the Win2D cache.
    }
    public void Dispose()
    {
        if(disposed) return;
        disposed=true;
        timer.Tick-=Tick;
        host.SizeChanged-=Resized;
        Release();
    }
}
