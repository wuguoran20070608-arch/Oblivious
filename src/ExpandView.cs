using System.Diagnostics;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    private bool _zooming,_settling;
    private CompositionRoundedRectangleGeometry? _mask;
    private float _fromHeight,_toHeight,_exposed,_tall;
    private long _zoomStart;
    private int _zoomGeneration;
    private double _duration,_returnY;
    private double DesiredHeight(double width,bool expanded)
    {
        double height=Root.ActualHeight;
        double normal=Math.Clamp(width*.227,222,Math.Clamp(height-490,225,315))+104*(TextScale-1);
        if(WrapTemperatures)normal+=Math.Max(0,TextScale-1.18)*(WrapWind?57:32);
        return expanded ? Math.Max(normal+64,Math.Clamp(Math.Min(width*.42+52,height*.61),305,570)) : normal;
    }

    // The source art is 3:1. A Canvas keeps the overscan outside the viewport until
    // the final rounded clip. Scaling an already-cropped brush would leave side bands.
    private void ArrangeBackdrop()
    {
        double w=Hero.ActualWidth,h=Hero.ActualHeight;
        double span=Math.Max(w,h*3);
        BackdropClip.Rect=new Windows.Foundation.Rect(0,0,w,h);
        Landscape.Width=span;
        Landscape.Height=h;
        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(Landscape,(w-span)/2);
    }
    private void ResizeScene()
    {
        double width=Root.ActualWidth;
        float goal=(float)DesiredHeight(width,_expanded);
        if(_expanded)_returnY=Scroller.VerticalOffset;
        bool animated=Motion && InteractiveMotion && _atmosphere.Running && Hero.ActualHeight>100 && Hero.IsLoaded;
        float start=_zooming?_exposed:(float)Hero.ActualHeight;
        if(!animated || Math.Abs(goal-start)<1)
        {
            SettleView(!_expanded);
            return;
        }
        ++_zoomGeneration;
        _settling=false;
        _fromHeight=_exposed=start;
        _toHeight=goal;
        _tall=(float)DesiredHeight(width,true);
        float range=Math.Max(1,_tall-(float)DesiredHeight(width,false));
        _duration=Math.Clamp(250*Math.Abs(goal-start)/range,112,250);
        _zoomStart=0;
        _zooming=true;
        // One layout on entry, one on exit. Only a clip and composition transforms move per frame.
        if(_mask==null)
        {
            _mask=Compositor.CreateRoundedRectangleGeometry();
            _mask.CornerRadius=new Vector2(12);
        }
        _mask.Size=new Vector2((float)Hero.ActualWidth,start);
        ElementCompositionPreview.GetElementVisual(Hero).Clip=Compositor.CreateGeometricClip(_mask);
        Hero.Height=_tall;
        if(Hero.ActualHeight>=_tall-1)_atmosphere.Redraw();
    }
    private static Vector3 Y(float offset)=>new(0,offset,0);
    private float ViewHeight(float width,float full)
    {
        if(!_zooming || _closed || full<_tall-1)return full;
        if(_zoomStart==0)_zoomStart=Stopwatch.GetTimestamp();
        double elapsed=Stopwatch.GetElapsedTime(_zoomStart).TotalMilliseconds;
#if VERIFY
        if(_holdZoom>=0)elapsed=_duration*_holdZoom;
#endif
        float phase=WindowsMotion.PointToPoint((float)(elapsed/_duration));
        _exposed=float.Lerp(_fromHeight,_toHeight,phase);
        float delta=_exposed-full;
        _mask!.Size=new Vector2(width,_exposed);
        // Match UniformToFill at each intermediate aspect ratio without distorting the artwork.
        float span=Math.Max(width,full*3);
        float factor=Math.Max(width,_exposed*3)/span;
        Landscape.CenterPoint=new Vector3(span/2,full/2,0);
        Landscape.Scale=new Vector3(factor,factor,1);
        Landscape.Translation=Y(delta*.5f);
        BaseShade.Scale=new Vector3(1,_exposed/full,1);
        Readings.Translation=Y(delta*.5f);
        BottomLine.Translation=Y(delta);
        var move=Y(delta);
        DemoCard.Translation=RealDataTitle.Translation=Forecast.Translation=More.Translation=Credits.Translation=move;
        if(_conditions.Key!=null)
        {
            var actual=Stage.Layout(width,full,_conditions,_atmosphere.ClearWidth,_atmosphere.HeaderHeight);
            var visible=Stage.Layout(width,_exposed,_conditions,_atmosphere.ClearWidth,_atmosphere.HeaderHeight);
            TravelerTarget.Translation=Y(visible.FootY-actual.FootY-(visible.PersonHeight-actual.PersonHeight)*.55f);
        }
        if(elapsed>=_duration&&!_settling)
        {
            _settling=true;
            int stamp=_zoomGeneration;
            DispatcherQueue.TryEnqueue(()=>
            {
                if(!_closed && stamp==_zoomGeneration && _zooming)SettleView(!_expanded);
            });
        }
        return _exposed;
    }
    private void SettleView(bool restore)
    {
        _zoomGeneration++;
        if(_zooming)
        {
            _zooming=false;
            _settling=false;
            ElementCompositionPreview.GetElementVisual(Hero).Clip=null;
            Landscape.Scale=BaseShade.Scale=Vector3.One;
            Landscape.Translation=BottomLine.Translation=Readings.Translation=TravelerTarget.Translation=Vector3.Zero;
            DemoCard.Translation=RealDataTitle.Translation=Forecast.Translation=More.Translation=Credits.Translation=Vector3.Zero;
        }
        _exposed=(float)DesiredHeight(Root.ActualWidth,_expanded);
        Hero.Height=_exposed;
        if(restore)Scroller.ChangeView(null,Math.Clamp(_returnY,0,Scroller.ScrollableHeight),null,true);
    }
}
