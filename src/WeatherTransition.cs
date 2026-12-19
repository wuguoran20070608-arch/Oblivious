using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    private readonly Border[] _plates=new Border[SceneWeather.Menu.Length];
    private readonly ImageBrush[] _photos=new ImageBrush[SceneWeather.Menu.Length];
    private int _requestId;
    private bool _isDecoding;
    private SceneWeather _committed;
    private Outfit _committedClothes;
    private BitmapImage? DisplayedPhoto=>_committed.Key==null?null:
        _photos[SceneBlend.Index(_committed.Key)].ImageSource as BitmapImage;
#if VERIFY
    private string? _forceFailure;
    private int _slowDecode;
#endif

    private void PrepareWeather()
    {
        for(int i=0;i<_plates.Length;i++)
        {
            _photos[i]=new ImageBrush{Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Center};
            _plates[i]=new Border{Opacity=0,Background=_photos[i],IsHitTestVisible=false};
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
        if(_scene!=_conditions.Key)
        {
            _scene=_conditions.Key;
            int id=++_requestId;
            int index=SceneBlend.Index(_scene);
            SkyStatus.Visibility=Visibility.Collapsed;
            if(_photos[index].ImageSource is BitmapImage { PixelWidth:>0 } loaded)
                CommitSky(index,loaded);
            else
            {
                _isDecoding=true;
                PresentCurrent();
                _=LoadingHint(id);
                _=DecodeScene(id,index,_scene);
            }
        }
        else if(!_isDecoding && _committed.Key==_scene)
        {
            _committed=_conditions;
            _committedClothes=_attire;
            PresentCurrent();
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
    private async Task DecodeScene(int id,int index,string key)
    {
        try
        {
#if VERIFY
            if(_slowDecode>0)await Task.Delay(_slowDecode);
            if(_forceFailure==key)throw new IOException("Simulated loss of local panorama");
#endif
            if(_closed || id!=_requestId)return;
            string file=Path.Combine(AppContext.BaseDirectory,"Assets","Scenes",key+".png");
            using var stream=File.OpenRead(file);
            using var random=stream.AsRandomAccessStream();
            var image=new BitmapImage();
            await image.SetSourceAsync(random);
            if(_closed || id!=_requestId)return;
            if(image.PixelWidth<1 || image.PixelHeight<1)throw new InvalidDataException("Blank panorama");
            CommitSky(index,image);
        }
        catch(Exception)
        {
            if(_closed || id!=_requestId)return;
            _isDecoding=false;
            SkyStatusLabel.Text=_committed.Key==null?"风景载入失败":"风景未更新";
            SkyStatus.Visibility=Visibility.Visible;
            _scene=null; // The next refresh can retry the same local file.
            PresentCurrent();
        }
    }
    private void CommitSky(int index,BitmapImage image)
    {
        _isDecoding=false;
        _photos[index].ImageSource=image;
        _committed=_conditions;
        _committedClothes=_attire;
        SkyStatus.Visibility=Visibility.Collapsed;
        PresentCurrent();
    }
    private void PresentCurrent()
    {
        bool paused=_minimized || _outOfView || (_preview==null && _vm.Report==null);
        if(_committed.Key!=null)
            _atmosphere.Show(_committed,_committedClothes,Quality,_vm.Prefs.ShowPerson,paused);
        UpdateAudio();
    }
}
