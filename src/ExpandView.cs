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

    // Keep each source plate on its own camera when two different places overlap.
    private void ArrangeBackdrop()
    {
        float w=(float)Hero.ActualWidth,h=(float)Hero.ActualHeight;
        if(w<=0 || h<=0)return;
        BackdropClip.Rect=new Windows.Foundation.Rect(0,0,w,h);
        Landscape.Width=w;
        Landscape.Height=h;
        ApplyCamera(w,h,h);
    }

    private void ApplyCamera(float width,float height,float full)
    {
        var mix=_atmosphere.Blend;
        for(int i=0;i<_plates.Length;i++)
        {
            if(_photos[i]?.ImageSource==null)continue;
            var view=ArtFrame.Fit(width,height,mix.At(i).Landscape);
            var image=_art[i];
            float pad=0;
            if(_photos[i].ImageSource is Microsoft.UI.Xaml.Media.Imaging.BitmapSource {PixelWidth:>0} plate &&
                mix.At(i).Surface?.Plan.NeedsTopMargin()==true)
                pad=view.Height*(3f*plate.PixelHeight/plate.PixelWidth-1);
            float sy=(view.Height+pad)/full;
            image.Scale=new Vector3(view.Width/width,sy,1);
            image.Translation=new Vector3(view.Left,view.Top-pad,0);
            var edge=_extension[i];
            if(view.Left>.01f)
            {
                edge.Visibility=Visibility.Visible;
                ((Microsoft.UI.Xaml.Media.RectangleGeometry)edge.Clip).Rect=new Windows.Foundation.Rect(0,0,
                    width*ArtFrame.Seam,full);
                edge.Scale=new Vector3(view.Split/(width*ArtFrame.Seam),sy,1);
                edge.Translation=new Vector3(0,view.Top-pad,0);
            }
            else edge.Visibility=Visibility.Collapsed;
        }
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
        ApplyCamera(width,_exposed,full);
        BaseShade.Scale=new Vector3(1,_exposed/full,1);
        Readings.Translation=Y(delta*.5f);
        BottomLine.Translation=PlaceCaption.Translation=Y(delta);
        var move=Y(delta);
        DemoCard.Translation=RealDataTitle.Translation=Forecast.Translation=Credits.Translation=move;
        if(_committed.Key!=null)
        {
            var visible=Stage.Layout(width,_exposed,_committed,_atmosphere.ClearWidth,_atmosphere.HeaderHeight);
            float tw=Math.Max(46,visible.PersonHeight*.46f), th=visible.PersonHeight*1.06f;
            float sx=tw/(float)Math.Max(1,TravelerTarget.Width);
            float sy=th/(float)Math.Max(1,TravelerTarget.Height);
            TravelerTarget.Scale=new Vector3(sx,sy,1);
            TravelerTarget.Translation=new Vector3(visible.FootX-tw*.5f-(float)Microsoft.UI.Xaml.Controls.Canvas.GetLeft(TravelerTarget),
                visible.FootY-th+3-(float)Microsoft.UI.Xaml.Controls.Canvas.GetTop(TravelerTarget),0);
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
            Landscape.Scale=TravelerTarget.Scale=BaseShade.Scale=Vector3.One;
            Landscape.Translation=BottomLine.Translation=PlaceCaption.Translation=Readings.Translation=TravelerTarget.Translation=Vector3.Zero;
            DemoCard.Translation=RealDataTitle.Translation=Forecast.Translation=Credits.Translation=Vector3.Zero;
        }
        _exposed=(float)DesiredHeight(Root.ActualWidth,_expanded);
        Hero.Height=_exposed;
        ArrangeBackdrop();PlaceTraveler();
        if(restore)Scroller.ChangeView(null,Math.Clamp(_returnY,0,Scroller.ScrollableHeight),null,true);
    }
}
