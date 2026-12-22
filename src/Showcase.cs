using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Oblivious.Core;
using Windows.System;
using static Oblivious.Core.WeatherService;
using static Oblivious.WeatherViewModel;

namespace Oblivious;

public sealed partial class MainWindow
{
    private readonly Soundscape _ambience = new();
    private bool _expanded, _outOfView, _editing, _hasFocus;
    private Clothing? _lastLayer;
    private SceneWeather _conditions;
    private Outfit _attire;
    private readonly Flyout _wardrobe = new() { Placement=FlyoutPlacementMode.Top };

    private void SetupShowcase()
    {
        PrepareWeather();
        _atmosphere.Camera=ViewHeight;
        _atmosphere.OutfitChanged+=()=>
        {
            if(_preview!=null)DispatcherQueue.TryEnqueue(ShowWornClothes);
        };
        _atmosphere.Failed += _ => DispatcherQueue.TryEnqueue(() =>
        {
            if (!_closed) Warn("动态场景暂不可用", "已保留天气背景和预报。请重新启动应用或检查显卡驱动。");
        });
        _ambience.Failed += () => DispatcherQueue.TryEnqueue(() =>
        {
            if (_closed) return;
            _vm.Prefs.Ambient=false;
            SoundLabel(); SaveSettings();
            Warn("无法播放环境音", "请检查音频输出设备。");
        });
        Activated += (_,e) =>
        {
            _hasFocus=e.WindowActivationState!=WindowActivationState.Deactivated;
            SyncPrecipitationMotion();
            UpdateAudio();
        };
        Hero.SizeChanged += (_,_) => { ArrangeBackdrop(); UpdateProtection(); CheckViewport(); };
        Scroller.ViewChanged += (_,_) => CheckViewport();
        Scroller.SizeChanged += (_,_) => CheckViewport();
        SkyPicker.ItemsSource=Scenes.Select(s=>s.Name).ToArray();
        SkyPicker.SelectionChanged += (_,_) =>
        {
            if (!_editing && SkyPicker.SelectedIndex>=0) SetPreview(Scenes[SkyPicker.SelectedIndex].Key);
        };
        SpeedSlider.ValueChanged += (_,_) => DialChanged();
        DirectionSlider.ValueChanged += (_,_) => DialChanged();
        HeatSlider.ValueChanged += (_,_) => DialChanged();
        Expand.Click += (_,_) => ToggleExpansion();
        AudioToggle.Click += (_,_) => ToggleSound(!_vm.Prefs.Ambient);
        DemoStart.Click += (_,_) => StartDemo(DemoStart.FocusState==FocusState.Keyboard);
        DemoMenuItem.Click+=(_,_)=>StartDemo(true);
        RefreshMenuItem.Click+=(_,_)=>RefreshNow();
        Readings.SizeChanged+=(_,_)=>UpdateProtection();
        HeroHeader.SizeChanged+=(_,_)=>UpdateProtection();
        BottomLine.SizeChanged+=(_,_)=>UpdateProtection();
        OfflineDemo.Click += (_,_) => StartDemo(OfflineDemo.FocusState==FocusState.Keyboard);
        EndPreview.Click += (_,_) => ExitDemo(EndPreview.FocusState==FocusState.Keyboard);
        var exit=new KeyboardAccelerator {Key=VirtualKey.Escape};
        exit.Invoked += (_,e) => e.Handled=EscapeView();
        Root.KeyboardAccelerators.Add(exit);
        TravelerTarget.Flyout=_wardrobe;
        OutfitButton.Click+=(_,_)=>_wardrobe.ShowAt(OutfitButton);
        _wardrobe.Opening+=(_,_)=>BuildOutfit();
        _wardrobe.Content=new StackPanel();
        SoundLabel();
    }

    private void ToggleExpansion()
    {
        _expanded=!_expanded;
        ResizeScene();
        ExpandIcon.Glyph=_expanded?"\uE73F":"\uE740";
        ExpandText.Text=_expanded?"收起风景":"展开风景";
        DescribeButton(Expand,ExpandText.Text);
    }

    private static void DescribeButton(Button button,string label)
    {
        ToolTipService.SetToolTip(button,label);
        AutomationProperties.SetName(button,label);
    }

    private void ToggleSound(bool enabled)
    {
        _vm.Prefs.Ambient=enabled;
        SoundLabel();
        UpdateAudio();
        SaveSettings();
    }
    private void SoundLabel()
    {
        bool on=_vm.Prefs.Ambient;
        AudioIcon.Glyph=on?"\uE767":"\uE74F";
        DescribeButton(AudioToggle,on?"关闭环境音":"开启环境音");
        DescribeButton(Expand,ExpandText.Text);
    }
    private void UpdateAudio()
    {
        if (_closed) return;
        _ambience.Update(_committed,_vm.Prefs.Ambient && _hasFocus && !_minimized && !_outOfView &&
            (_preview!=null || _vm.Report!=null) && _committed.Key!=null);
    }

    private void CheckViewport()
    {
        if (_closed || !Hero.IsLoaded || !Scroller.IsLoaded || Hero.ActualHeight<1) return;
        double y=Hero.TransformToVisual(Scroller).TransformPoint(new Windows.Foundation.Point(0,0)).Y;
        bool hidden=_atlasFull || y+Hero.ActualHeight<=0 || y>=Scroller.ActualHeight;
        if (_outOfView==hidden) return;
        _outOfView=hidden;
        AnimateScene();
    }

    private void UpdatePanels()
    {
        bool demo=_preview!=null, live=_vm.Report!=null;
        Dashboard.Visibility=Show(demo || live);
        // Move focus off the disappearing empty state before WinUI picks the first title-bar control.
        if (live && !demo && OfflineDemo.FocusState!=FocusState.Unfocused)
            Star.Focus(OfflineDemo.FocusState);
        Empty.Visibility=Show(!live && !demo);
        Forecast.Visibility=More.Visibility=Credits.Visibility=Show(live);
        Star.Visibility=Pin.Visibility=TimePill.Visibility=DemoStart.Visibility=ToolDivider.Visibility=Show(!demo);
        DemoMarker.Visibility=EndPreview.Visibility=DemoCard.Visibility=Show(demo);
        ToolbarLayout(Root.ActualWidth);
        RealDataTitle.Visibility=Show(demo && live);
        if (_vm.Report is {} w)
            RealDataTitle.Text=$"{w.City.Name}  ·  当地预报     {w.Time:M月d日 HH:mm} {(w.IsCached?"缓存":"更新")}";
    }

    private void SetPreview(string? key)
    {
        if (_closed) return;
        _wardrobe.Hide();
        if(_atlasFull)ShowFullAtlas(false,false);
        bool entering=key!=null && _preview==null;
        if(entering && _returnToHour!=null)
        {
            _returnToHour=null;
            DrawHours();
        }
        if (entering) CancelLocation();
        if (key == null || entering) _samplePlace = null;
        _preview=key;
        if (key!=null)
        {
            if (_vm.Report==null && !_expanded) ToggleExpansion();
            _editing=true;
            var chosen=SceneWeather.Demo(key);
            SkyPicker.SelectedIndex=Array.FindIndex(Scenes,s=>s.Key==key);
            HeatSlider.Value=chosen.Feels;
            SpeedSlider.Value=chosen.Speed;
            DirectionSlider.Value=chosen.Direction;
            _editing=false;
        }
        WeatherText();
        if(entering)Scroller.ChangeView(null,0,null,true);
    }

    private void DialChanged()
    {
        if (_editing || _closed || _preview==null) return;
        ShowDemoReadings();
    }
    private SceneWeather DemoWeather => SceneWeather.Demo(_preview!,HeatSlider.Value,SpeedSlider.Value,(int)DirectionSlider.Value);
    private void ShowDemoReadings()
    {
        var s=DemoWeather;
        Place.Text="场景演示";
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(Place, Place.Text);
        ToolTipService.SetToolTip(Place,"模拟读数仅用于体验场景，不影响当地预报。");
        Updated.Text="";
        Temp.Text=_vm.Degree(s.Feels);
        ToolTipService.SetToolTip(Temp,"演示体感温度 "+_vm.Unit);
        Condition.Text=s.Key=="dusk"?"晚霞":s.Name;
        var image=s.Key switch
        {
            "day"=>"sun","night"=>"moon","cloud"=>"partly","cloudnight"=>"partly-night",
            "overcast"=>"cloud","dusk"=>"partly","fog"=>"fog",_=>s.Key
        };
        var uri=new Uri("ms-appx:///Assets/Weather/"+image+".png");
        if (ConditionIcon.Source is not Microsoft.UI.Xaml.Media.Imaging.BitmapImage bmp || bmp.UriSource!=uri)
            ConditionIcon.Source=Picture("Weather/"+image);
        Feels.Text="体感温度（"+_vm.Unit+"）";
        WindReading.Text=VisibleWind(s);
        DemoHeat.Text="体感温度    "+_vm.Degree(s.Feels)+_vm.Unit[^1];
        DemoSpeed.Text=$"风速    {s.Speed:0.#} km/h";
        DemoFrom.Text=$"风向    {Direction(s.Direction)}  {s.Direction}°";
        AnimateScene();
        ShowWornClothes();
    }

    private void ShowWornClothes()
    {
        if(_closed || _preview==null)return;
        // Keep the meteorological dial live, but let the accessory label wait for the pose.
        var clothes=Motion && _vm.Prefs.ShowPerson && _atmosphere.Ready && _scene!=null ?
            _atmosphere.PresentedOutfit??_attire : _attire;
        Today.Text=clothes.BaseName;
        Summary.Text=clothes.Accessory;
        UpdateSummary();
    }
    private bool WrapTemperatures=>TextScale>1.04 && Root.ActualWidth/TextScale<525;
    private bool WrapWind=>TextScale>1.12 && Root.ActualWidth/TextScale<381;
    private string VisibleWind(SceneWeather s)
    {
        if(WrapWind && s.Direction>=0 && s.Speed>=.5 && double.IsFinite(s.Speed))
            return $"{Direction(s.Direction)}\n{s.Speed:0.#} km/h";
        return s.WindText;
    }
    private string LiveFeels(Weather weather)
    {
        var today=weather.Days[0];
        string feel=weather.HasFeels ? $"体感 {_vm.Degree(weather.FeelsLike)}{_vm.Unit[^1]}":"体感暂无";
        string high=_vm.Degree(today.High),low=_vm.Degree(today.Low);
        return WrapTemperatures?$"{feel}\n↑{high}  ↓{low}":$"{feel}    ↑ {high}    ↓ {low}";
    }
    private static string WindDescription(SceneWeather s)
    {
        if(s.Direction<0 || !double.IsFinite(s.Speed))return "暂无完整风向和风速数据";
        var bearing=s.Landscape?.Plan?.Bearing;
        string note=bearing is >=0 ? $"画面朝向约 {bearing}°，风随视角换算。" :
            s.Landscape==null ? "镜头朝北，风从来向吹向对侧。" : "画面朝向未核实，风向按朝北视角演示。";
        return $"风速 {s.Speed:0.#} km/h   ·   来向 {s.Direction}°\n"+note;
    }

    private void AnimateScene()
    {
        if (_closed) return;
        if(!InteractiveMotion)FinishMicroMotion();
        else SyncPrecipitationMotion();
        if(_zooming && (!Motion || !InteractiveMotion))SettleView(false);
        if (_preview==null && _vm.Report==null)
        {
            _decode?.Cancel();
            ++_requestId;_scene=null;_isDecoding=false;
            PresentCurrent();
            return;
        }
        var s=_preview!=null?DemoWeather:SceneWeather.Live(_vm.Report!);
        _conditions=s with { Landscape=PlaceIndex.For(SceneCity), Illumination=_vm.Prefs.Illumination };
        ToolTipService.SetToolTip(WindReading,WindDescription(_conditions));
        _attire=Outfit.Choose(s,_preview==null?_lastLayer:null);
        RequestScene();
    }

    private void PlaceTraveler()
    {
        TravelerTarget.Visibility=Show(_vm.Prefs.ShowPerson && _atmosphere.Error==null);
        if (_conditions.Key==null || Hero.ActualWidth<1 || Hero.ActualHeight<1) return;
        var stage=Stage.Layout((float)Hero.ActualWidth,(float)Hero.ActualHeight,_committed.Key==null?_conditions:_committed,
            _atmosphere.ClearWidth,_atmosphere.HeaderHeight);
        TravelerTarget.Visibility=Show(stage.PersonHeight>0 && _vm.Prefs.ShowPerson && _atmosphere.Error==null);
        TravelerTarget.Width=Math.Max(46,stage.PersonHeight*.46);
        TravelerTarget.Height=stage.PersonHeight*1.06;
        Canvas.SetLeft(TravelerTarget,stage.FootX-TravelerTarget.Width*.5);
        Canvas.SetTop(TravelerTarget,stage.FootY-TravelerTarget.Height+3);
    }

    private void BuildOutfit()
    {
        var s=_conditions;
        var clothes=_attire;
        var host=new StackPanel { Spacing=9, Width=252, RequestedTheme=Root.RequestedTheme };
        host.Children.Add(Text(_preview==null?"今日穿搭建议":"演示穿搭建议",18,true));
        void Paragraph(string body,bool secondary=false)
        {
            var item=Text(body,secondary?13:14);
            item.TextWrapping=TextWrapping.Wrap;
            item.TextTrimming=TextTrimming.None;
            if (secondary) item.Foreground=Muted;
            host.Children.Add(item);
        }
        Paragraph($"{clothes.BaseName}  ·  {clothes.Accessory}");
        string basis=double.IsFinite(s.Feels) ? "体感 "+_vm.Degree(s.Feels)+_vm.Unit[^1] :
            "暂无体感读数，参考气温 "+_vm.Degree(s.Temperature)+_vm.Unit[^1];
        Paragraph(basis+"，"+s.WindText+"。",true);
        string reason=clothes.Hood ? (s.Key=="storm"?"雷雨时收伞，换上带风帽的雨衣。":"风较大，收起雨伞，改穿连帽雨衣。") :
            clothes.HasUmbrella ? "正在下雨，撑伞并穿上防水鞋。" :
            clothes.SnowBoots ? "雪天增加保暖层、针织帽和防滑靴。" :
            clothes.SunHat ? $"紫外线指数 {s.Uv:0.#}，戴上宽檐帽遮阳。" :
            clothes.Scarf ? "寒冷天气用围巾和手套保暖。" :
            s.Speed>=30 ? "风较大，旅行者会迎风调整站姿。" : "旅行者会随体感温度换装。";
        Paragraph(reason,true);
        if (_preview==null && !s.Snow && !s.Rain && _vm.Report is { IsCached:false } w &&
            w.Hours.Skip(1).Take(6).Any(h=>h.RainChance>=40)) Paragraph("未来 6 小时可能有降水，出门可带伞。",true);
        host.Children.Add(new Border {Height=1,Background=Divider});
        bool visible=_vm.Prefs.ShowPerson;
        if(visible && _committed.Landscape!=null && TravelerTarget.Visibility!=Visibility.Visible)
            Paragraph("此处没有合适的落脚点。切换到可站立的风景后，旅行者会再次出现。",true);
        string action=visible?"隐藏旅行者":"显示旅行者";
        var hide=ButtonFor(action,34);
        hide.Content=action;
        ToolTipService.SetToolTip(hide,"也可在设置中切换");
        hide.Click+=(_,_)=>{ _wardrobe.Hide(); SetPerson(!visible); };
        host.Children.Add(hide);
        _wardrobe.Content=host;
    }
    private void SetPerson(bool visible)
    {
        _vm.Prefs.ShowPerson=visible;
        AnimateScene();
        SaveSettings();
    }
    private void UpdateSummary()
    {
        double effective = Root.ActualWidth / TextScale;
        bool caption = _preview != null || (_committed.Landscape != null && effective >= 395);
        bool stack = effective < 428 || (caption && _preview == null && effective < 592);
        Today.Visibility=Show(!stack || _preview!=null);
        Separator.Visibility=Show(!stack);
        BottomLine.Orientation=stack ? Orientation.Vertical : Orientation.Horizontal;
        BottomLine.Spacing=stack?1:12;
        Summary.Visibility=Show(true);
        PlaceCaption.Visibility = Show(caption);
        Landmark.MaxWidth = Math.Max(52, Math.Min(252, Root.ActualWidth * .37 - 64));
        double width=Math.Min(Root.ActualWidth,1472)-95-(PlaceCaption.Visibility==Visibility.Visible?PlaceCaption.ActualWidth+14:0);
        Summary.MaxWidth=Math.Max(150,width-(stack?0:159*TextScale));
        ToolTipService.SetToolTip(Summary,Summary.Text);
    }
    private void ToolbarLayout(double width)
    {
        bool demo=_preview!=null;
        double effective=width/TextScale;
        bool overflow=effective<415 && !demo;
        bool iconOnly=width<610 || effective<515;
        HeroHeader.ColumnSpacing=width<615?6:10;
        CityCluster.ColumnSpacing=width<615?5:8;
        Updated.Visibility=Show(!overflow && (effective>=485 || width>=650));
        TimePill.Visibility=Show(!demo&&!overflow);
        TimePill.Padding=Updated.Visibility==Visibility.Collapsed?new Thickness(2,0,2,0):new Thickness(12,0,2,0);
        TimePill.Height=34+Math.Max(0,TextScale-1.47)*15;
        ExitLabel.Visibility=Show(effective>=442);
        DemoCaption.Visibility=Show(width>=780 && effective>650);
        ExpandText.Visibility=Show(width>=1050 && effective>825);
        DemoStart.Visibility=Show(!demo && !overflow);
        MoreScene.Visibility=Show(overflow);
        ToolDivider.Visibility=Show(!demo);
        OutfitButton.Visibility=Visibility.Visible;
        TopTools.Margin=new Thickness(0);
        Place.MaxWidth=double.PositiveInfinity;
        DemoStart.Padding=new Thickness(iconOnly?8:10,0,iconOnly?8:10,0);
        UpdateSummary();
    }
    private void UpdateProtection()
    {
        if(_closed||Hero.ActualWidth<4)return;
        double x=Readings.ActualWidth+HeroInner.Padding.Left;
        double width=Hero.ActualWidth;
        float oldWidth=_atmosphere.ClearWidth,oldHeader=_atmosphere.HeaderHeight;
        _atmosphere.ClearWidth=(float)Math.Min(width*.66,x);
        _atmosphere.HeaderHeight=(float)(HeroHeader.ActualHeight+HeroInner.Padding.Top);
        double edge=Math.Clamp((x+15)/width,.26,.68);
        ReadableEdge.Offset=edge;
        ReadableFade.Offset=Math.Min(.99,edge+Math.Clamp(.22*width,92,285)/width);
        PlaceTraveler();
        if(!_atmosphere.Running && _atmosphere.Ready && (oldWidth!=_atmosphere.ClearWidth || oldHeader!=_atmosphere.HeaderHeight))
            _atmosphere.Redraw();
    }
    private void ShowcaseLayout(double width)
    {
        bool tight=width<660,narrow=width<840+340*(TextScale-1);
        if(_zooming)SettleView(false);
        Hero.Height=DesiredHeight(width,_expanded);
        double scaled=Math.Max(0,TextScale-1);
        HeroInner.Padding=tight?new Thickness(17,13,14,13):new Thickness(28,18,20,18);
        Temp.FontSize=(tight?61:width<780?73:84)/(1+scaled*(WrapWind?.82:.65));
        Place.FontSize=tight?21:25;
        ConditionIcon.Width=ConditionIcon.Height=tight?28:34;
        Condition.FontSize=(tight?19:22)/(1+scaled*.37);
        Feels.FontSize=tight?13:15;
        WindReading.FontSize=tight?13:14;
        if(_preview==null && _vm.Report is {} active)
        {
            Feels.Text=LiveFeels(active);
            WindReading.Text=VisibleWind(SceneWeather.Live(active));
        }
        if(_preview!=null)WindReading.Text=VisibleWind(DemoWeather);
        Readings.Spacing=tight?11:19;
        ToolbarLayout(width);
        Veil.Width=double.NaN;
        Veil.HorizontalAlignment=HorizontalAlignment.Stretch;
        UpdateProtection();
        Grid.SetRow(BreezeDial,narrow?1:0);
        Grid.SetRow(CompassDial,narrow?1:0);
        Grid.SetColumn(BreezeDial,narrow?0:2);
        Grid.SetColumn(CompassDial,narrow?1:3);
        Dials.ColumnSpacing=narrow?14:26;
        Dials.ColumnDefinitions[0].Width=new GridLength(narrow?1:.78,GridUnitType.Star);
        for (int i=2;i<4;i++) Dials.ColumnDefinitions[i].Width=narrow?new GridLength(0):new GridLength(1,GridUnitType.Star);
    }
}
