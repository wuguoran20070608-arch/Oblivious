using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    private readonly Grid[] _plates=new Grid[SceneBlend.Capacity];
    private readonly Border[] _art=new Border[SceneBlend.Capacity];
    private readonly Border[] _extension=new Border[SceneBlend.Capacity];
    private readonly ImageBrush[] _photos=new ImageBrush[SceneBlend.Capacity];
    private int _requestId;
    private bool _isDecoding;
    private SceneWeather _committed, _requested;
    private Outfit _committedClothes;
    private CancellationTokenSource? _decode;
    private BitmapSource? DisplayedPhoto=>_atmosphere.Blend.Target < 0 ? null :
        _photos[_atmosphere.Blend.Target].ImageSource as BitmapSource;
#if VERIFY
    private string? _forceFailure, _brokenPlace;
    private int _slowDecode;
#endif

    private void PrepareWeather()
    {
        for(int i=0;i<_plates.Length;i++)
        {
            _photos[i]=new ImageBrush{Stretch=Stretch.Fill};
            _plates[i]=new Grid{Opacity=0,IsHitTestVisible=false};
            _art[i]=new Border{Background=_photos[i]};
            _extension[i]=new Border{Background=_photos[i],Clip=new RectangleGeometry(),Visibility=Visibility.Collapsed};
            _plates[i].Children.Add(_art[i]);
            _plates[i].Children.Add(_extension[i]);
            Landscape.Children.Add(_plates[i]);
        }
        _atmosphere.BlendChanged+=PaintWeather;
    }

    private void PaintWeather(SceneBlend state)
    {
        if(_closed)return;
        for(int i=0;i<state.Count;i++)
        {
            double opacity=state.Opacity(i);
            if(_plates[i].Opacity!=opacity)_plates[i].Opacity=opacity;
            if(!state.InFlight && i!=state.Target && _photos[i].ImageSource!=null)
                _photos[i].ImageSource=null;
        }
        Twilight.Opacity=state.Twilight;
    }

    private void RequestScene()
    {
        if(_scene==null || !SceneBlend.SameView(_requested,_conditions))
        {
            _scene=_conditions.Key;
            _requested=_conditions;
            _decode?.Cancel();
            int id=++_requestId;
            var blend=_atmosphere.Blend;
            int index=blend.Slot(_requested);
            SkyStatus.Visibility=Visibility.Collapsed;
            if(SceneBlend.SameView(blend.At(index),_requested) &&
                _photos[index].ImageSource is BitmapSource { PixelWidth:>0 } loaded)
                CommitSky(loaded,blend.At(index).Landscape,blend.At(index).Surface);
            else
            {
                _isDecoding=true;
                PlaceCaption.Visibility=Visibility.Collapsed;
                PresentCurrent();
                _=LoadingHint(id);
                _=DecodeScene(id,_requested);
            }
        }
        else if(!_isDecoding && _committed.Key==_scene)
        {
            _committed=_conditions with { Landscape=_committed.Landscape, Surface=_committed.Surface };
            _committedClothes=_attire;
            PresentCurrent();
            UpdateCaption();
        }
        else PresentCurrent();
        PlaceTraveler();
    }
    private async Task LoadingHint(int id)
    {
        await Task.Delay(185);
        if(_closed||id!=_requestId||!_isDecoding)return;
        SkyStatusLabel.Text="载入风景…";SkyStatus.Visibility=Visibility.Visible;
    }

    private async Task DecodeScene(int id,SceneWeather request)
    {
        using var source=new CancellationTokenSource();
        _decode=source;
        try
        {
#if VERIFY
            if(_slowDecode>0)await Task.Delay(_slowDecode,source.Token);
            if(_forceFailure==request.Key)throw new IOException("Simulated loss of local panorama");
#endif
            if(_closed || id!=_requestId)return;
            var area=request.Landscape;
            while(area!=null)
            {
                try
                {
#if VERIFY
                    if(_brokenPlace==area.Code)throw new IOException("Missing local landmark");
#endif
                    var photo=await PlaceLighting.LoadAsync(area,request,source.Token);
                    if(!_closed && id==_requestId)CommitSky(photo.Image,photo.Surface==null ? area with{Uncalibrated=true}:area,photo.Surface);
                    return;
                }
                catch(Exception ex) when (ex is IOException or UnauthorizedAccessException or
                    System.Runtime.InteropServices.COMException or ArgumentException or InvalidDataException)
                {
                    // A damaged district plate should not hide the live weather. Fall back to
                    // its own city, then to the original weather panorama, never another district.
                    area=area.WholeCity ? null : PlaceIndex.CityEntry(area.Parent);
                }
            }
            if(_closed || id!=_requestId)return;
            string file=Path.Combine(AppContext.BaseDirectory,"Assets","Scenes",request.Key+".png");
            using var stream=File.OpenRead(file);
            using var random=stream.AsRandomAccessStream();
            var image=new BitmapImage();
            await image.SetSourceAsync(random);
            if(_closed || id!=_requestId)return;
            if(image.PixelWidth<1 || image.PixelHeight<1)throw new InvalidDataException("Blank panorama");
            CommitSky(image,null);
        }
        catch(Exception)
        {
            if(_closed || id!=_requestId)return;
            _isDecoding=false;
            SkyStatusLabel.Text=_committed.Key==null?"风景载入失败":"风景未更新";
            SkyStatus.Visibility=Visibility.Visible;
            _scene=null;
            PresentCurrent();
        }
        finally { if (_decode==source)_decode=null; }
    }

    private void CommitSky(BitmapSource image,PlaceEntry? actual, SurfaceData? surface=null)
    {
        _isDecoding=false;
        _committed=_conditions with { Landscape=actual, Surface=surface };
        int index=_atmosphere.Blend.Slot(_committed);
        _photos[index].ImageSource=image;
        _committedClothes=_attire;
        SkyStatus.Visibility=Visibility.Collapsed;
        PresentCurrent();
        ArrangeBackdrop();
        PlaceTraveler();
        UpdateCaption();
    }

    private void UpdateCaption()
    {
        var area=_committed.Landscape;
        ToolTipService.SetToolTip(WindReading,WindDescription(_committed));
        bool demo=_preview!=null;
        Landmark.Text=area==null ? "选择演示风景" : demo && Root.ActualWidth/TextScale>=760 ?
            $"{(area.WholeCity?area.Parent:area.District)} · {area.Landmark}" : area.Landmark;
        string name=area == null ? "经典山湖" : $"{area.City.Name} · {area.Landmark}";
        DescribeButton(PlaceCaption,name+(demo?"，选择演示风景":"，切换地点"));
        UpdateSummary();
    }

    private void PresentCurrent()
    {
        bool paused=_minimized || _outOfView || (_preview==null && _vm.Report==null);
        if(_committed.Key!=null)
            _atmosphere.Show(_committed,_committedClothes,Quality,_vm.Prefs.ShowPerson,paused);
        UpdateAudio();
    }
}
