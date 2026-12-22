using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;

namespace Oblivious;

public sealed partial class MainWindow
{
    private sealed record Section(string Name,string Glyph,FrameworkElement Anchor,Func<Control?>? Focus=null);
    private readonly List<Section> _sections=[];
    private string[] NavNames=>_sections.Select(s=>s.Name).ToArray();
    private void RegisterSections()
    {
        _sections.Add(new("当前天气","\uE706",Hero,()=>Star));
        _sections.Add(new("每小时预报","\uE823",HourlyCard,()=>_hourPool.ElementAtOrDefault(SelectedColumn)?.Button));
        _sections.Add(new("未来七天","\uE787",WeekCard,()=>_days[0]));
        RegisterAdditionalSections();
    }
    partial void RegisterAdditionalSections();
    private readonly List<Button> _navItems = new();
    private readonly List<Border> _navMarks = new();
    private readonly DispatcherTimer _navEnter = new(){Interval=TimeSpan.FromMilliseconds(140)};
    private readonly DispatcherTimer _navLeave = new(){Interval=TimeSpan.FromMilliseconds(240)};
    private bool _navOpen, _navSmall, _navKeyboard, _navByClick;
    private long _navHoverAfter;
    private bool _navSuppressEnter=>Environment.TickCount64<_navHoverAfter;
    private int _navIndex;
    private int _navTarget = -1;
    private Control? _navReturn;
    private double _navLastOffset=double.NaN;
    private int _navPinned=-1;
    private long _navSequence;
    private double NavOffset(int index) {
        if(index==0)return 0;
        var e=index==1 && RealDataTitle.Visibility==Visibility.Visible?RealDataTitle:_sections[index].Anchor;
        return Math.Clamp(Scroller.VerticalOffset+e.TransformToVisual(Scroller).TransformPoint(new Point(0,0)).Y-12,0,Scroller.ScrollableHeight);
    }
    private bool NavReady => !_atlasFull && _vm.Report!=null && Forecast.Visibility==Visibility.Visible;
    private void StopNavTimers(){ _navEnter.Stop(); _navLeave.Stop(); }

    private void SetUpWeatherNav()
    {
        for(int i=0;i<_sections.Count;i++)
        {
            int id=i;
            var b=new Button {
                Style=(Style)Application.Current.Resources["SubtleButtonStyle"],
                BorderThickness=new Thickness(0),HorizontalAlignment=HorizontalAlignment.Stretch,
                HorizontalContentAlignment=HorizontalAlignment.Stretch, VerticalContentAlignment=VerticalAlignment.Stretch,
                CornerRadius=new CornerRadius(9), Padding=new Thickness(0)
            };
            var row=new StackPanel {Orientation=Orientation.Horizontal, Spacing=10, VerticalAlignment=VerticalAlignment.Center};
            row.Children.Add(new FontIcon { Glyph=_sections[i].Glyph,FontSize=16,Width=20,IsTextScaleFactorEnabled=false });
            row.Children.Add(new TextBlock {Text=_sections[i].Name, FontSize=14, VerticalAlignment=VerticalAlignment.Center});
            b.Content=new Border {CornerRadius=new CornerRadius(9), Padding=new Thickness(12,0,8,0), Child=row};
            b.Click+=(_,_)=>SelectNavSection(id);
            _navItems.Add(b); NavLinks.Children.Add(b);
            var holder=new Grid{Width=22,Height=11, HorizontalAlignment=HorizontalAlignment.Center};
            var disk=new Border {CornerRadius=new CornerRadius(11), HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center,Child=new FontIcon {Glyph=_sections[i].Glyph,FontSize=13,IsTextScaleFactorEnabled=false}};
            holder.Children.Add(disk); _navMarks.Add(disk); NavDots.Children.Add(holder);
        }
        ThumbShape.Height=40+13*(_sections.Count-1);
        NavThumb.Height=ThumbShape.Height+14;
        NavSurface.Shadow=new ThemeShadow();
        NavSurface.Translation=new System.Numerics.Vector3(0,0,22);
        SmallNav.Click+=(_,_)=>ToggleWeatherNav(SmallNav.FocusState==FocusState.Keyboard);
        NavThumb.Click+=(_,_)=>ToggleWeatherNav(NavThumb.FocusState==FocusState.Keyboard);
        NavTop.Click+=(_,_)=>SelectNavSection(0);
        NavRefresh.Click+=(_,_)=>{ CloseWeatherNav(_navKeyboard); if(!_loading) RefreshNow(); };
        _navEnter.Tick+=(_,_)=>{_navEnter.Stop();if(!_navOpen && !_navSmall && !_navSuppressEnter) OpenWeatherNav(false,false);};
        _navLeave.Tick+=(_,_)=>{_navLeave.Stop();if(!_navKeyboard && !_navByClick)CloseWeatherNav(false);};
        WeatherNav.PointerEntered+=(_,e)=>{
            _navLeave.Stop();
            if(!_navSmall && !_navOpen && !_navSuppressEnter &&
               e.Pointer.PointerDeviceType==Microsoft.UI.Input.PointerDeviceType.Mouse) _navEnter.Start();
        };
        WeatherNav.PointerExited+=(_,_)=>{
            _navHoverAfter=0;
            _navEnter.Stop();
            if (_navOpen && !_navKeyboard && !_navByClick) _navLeave.Start();
        };
        Root.AddHandler(UIElement.PointerPressedEvent,new PointerEventHandler((_,e)=>{
            if(!_navOpen)return;
            var at=e.GetCurrentPoint(WeatherNav).Position;
            if(at.X>=0 && at.Y>=0 && at.X<=WeatherNav.ActualWidth && at.Y<=WeatherNav.ActualHeight)return;
            if(_navSmall) {
                var p=e.GetCurrentPoint(SmallNav).Position;
                if(p.X>=0 && p.Y>=0 && p.X<=SmallNav.ActualWidth && p.Y<=SmallNav.ActualHeight)return;
            }
            CloseWeatherNav(false);
        }),true);
        Root.AddHandler(UIElement.PointerWheelChangedEvent,new PointerEventHandler((_,e)=>{
            var at=e.GetCurrentPoint(NavSurface).Position;
            if(_navOpen && at.X>=0 && at.Y>=0 && at.X<=NavSurface.ActualWidth && at.Y<=NavSurface.ActualHeight)return;
            _navTarget=-1; _navPinned=-1; ++_navSequence;
            if(_navOpen) CloseWeatherNav(false);
        }),true);
        NavSurface.PreviewKeyDown+=(_,e)=>{
            if(e.Key==VirtualKey.Escape){CloseWeatherNav(true);e.Handled=true;return;}
            if(e.Key is not (VirtualKey.Up or VirtualKey.Down or VirtualKey.Home or VirtualKey.End)) return;
            var items=_navItems.Concat(new[]{NavTop,NavRefresh}).Where(b=>b.IsEnabled).ToArray();
            int from=Array.FindIndex(items,b=>b.FocusState!=FocusState.Unfocused);
            int target=e.Key switch { VirtualKey.Home=>0,VirtualKey.End=>items.Length-1,
                VirtualKey.Up=>(from+items.Length-1)%items.Length, _=>(from+1)%items.Length };
            _navKeyboard=true; items[target].Focus(FocusState.Keyboard); e.Handled=true;
        };
        NavSurface.LostFocus+=(_,_)=>DispatcherQueue.TryEnqueue(()=>{
            if (!_closed) TraceNavigation("LostFocus");
            if(_closed || !_navOpen || !_navKeyboard)return;
            if(_navItems.All(b=>b.FocusState==FocusState.Unfocused) &&
                NavTop.FocusState==FocusState.Unfocused && NavRefresh.FocusState==FocusState.Unfocused) CloseWeatherNav(false);
        });
        var hotkey=new KeyboardAccelerator{Key=VirtualKey.F6};
        hotkey.Invoked+=(_,e)=>{if(NavReady){ToggleWeatherNav(true);e.Handled=true;}};
        Root.KeyboardAccelerators.Add(hotkey);
        Scroller.ViewChanged+=(_,e)=>{
            if(!e.IsIntermediate && _navTarget>=0 && Math.Abs(Scroller.VerticalOffset-NavOffset(_navTarget))<3)
                _navTarget=-1;
            SyncWeatherNav();
        };
        Scroller.SizeChanged+=(_,_)=>QueueNavSync();
        Dashboard.SizeChanged+=(_,_)=>QueueNavSync();
        HourlyCard.SizeChanged+=(_,_)=>QueueNavSync();
        SmallNav.SizeChanged+=(_,_)=>UpdateTitleBar();
        ArrangeWeatherNav(Root.ActualWidth);
        RenderWeatherNav();
        QueueNavSync();
        Activated += (_,e) => NavigationActivation(e.WindowActivationState);
    }

    partial void TraceNavigation(string action);

    private void NavigationActivation(WindowActivationState state)
    {
        TraceNavigation($"Activated {state}");
        if (state == WindowActivationState.Deactivated && _navOpen) CloseWeatherNav(false);
    }

    private bool _navSyncPending;
    private void QueueNavSync()
    {
        if (_closed || _navSyncPending) return;
        _navSyncPending=DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,()=>{
            _navSyncPending=false;
            SyncWeatherNav();
        });
    }

    private (bool Small, double Scale, double Height)? _navLayout;
    private int _paintedSection = -1;

    private void ArrangeWeatherNav(double width)
    {
        if(_navItems.Count==0 || _closed) return;
        bool small=width<800;
        if(small!=_navSmall) {
            if(_navOpen)CloseWeatherNav(false);
            _navSmall=small;
            UpdateTitleBar();
        }
        double textScale=TextScale;
        double height=Math.Max(160,Root.ActualHeight-TopBar.ActualHeight-24);
        if (_navLayout==(small,textScale,height)) return;
        _navLayout=(small,textScale,height);
        NavSurface.Width=Math.Min(width-22,Math.Round(174+122*(textScale-1)));
        NavSurface.MaxHeight=height;
        foreach(var b in _navItems){
            b.Height=Math.Ceiling(40+18*(textScale-1));
            var tile=(Border)b.Content;
            tile.Height=b.Height-4;
#if VERIFY
            var caption=(TextBlock)((StackPanel)tile.Child).Children[1];
            caption.IsTextScaleFactorEnabled=false;
            caption.FontSize=14*TextScale;
#endif
        }
        WeatherNav.VerticalAlignment=small?VerticalAlignment.Top:VerticalAlignment.Center;
        WeatherNav.Margin=small?new Thickness(2,5,0,0):new Thickness(2,0,0,0);
        SyncWeatherNav();
    }

    private void SyncWeatherNav()
    {
        if(_closed || _navItems.Count==0)return;
        bool ready=NavReady;
        var next=Show(_navSmall && ready);
        if(SmallNav.Visibility!=next) {
            if(ready && !_navSmall && SmallNav.FocusState==FocusState.Keyboard){
                WeatherNav.Visibility=Visibility.Visible;
                NavThumb.Focus(FocusState.Keyboard);
            }
            SmallNav.Visibility=next;
            if(ready && _navSmall && NavThumb.FocusState==FocusState.Keyboard)
                SmallNav.Focus(FocusState.Keyboard);
            AppIdentity.Visibility=Show(next!=Visibility.Visible);
            UpdateTitleBar();
        }
        WeatherNav.Visibility=Show(ready && (!_navSmall || _navOpen));
        if(!ready || !WeekCard.IsLoaded || Scroller.ViewportHeight<1)return;
        double y=Scroller.VerticalOffset, bottom=Scroller.ScrollableHeight;
        if (_navTarget>=0) { _navLastOffset=y; return; }
        double marker=Math.Min(150,Scroller.ViewportHeight*.24);
        int active=0;
        for(int i=1;i<_sections.Count;i++){
            var anchor=_sections[i].Anchor;
            if(anchor.Visibility!=Visibility.Visible || !anchor.IsLoaded)continue;
            if(y>1 && (bottom-y<=2 || anchor.TransformToVisual(Scroller).TransformPoint(new Point(0,0)).Y<=marker))active=i;
        }
        if(_navPinned>=0){
            if(Math.Abs(y-NavOffset(_navPinned))<4 || Math.Abs(y-_navLastOffset)<1)active=_navPinned;
            else _navPinned=-1;
        }
        _navLastOffset=y;
        if(active!=_navIndex){ _navIndex=active; PaintNavSelection(); }
    }

    private void RenderWeatherNav()
    {
        if(_navItems.Count==0 || _closed) return;
        Brush Sheet(bool thumb)
        {
            if(Contrast)return NormalBackground;
            int tint=Dark ? (thumb?0x414D62:0x293648) : (thumb?0xDAE5F2:0xF8FBFF);
            return new AcrylicBrush {TintColor=Tint(tint),TintOpacity=thumb?.75:.83,
                TintLuminosityOpacity=Dark?.78:.87,FallbackColor=Tint(tint)};
        }
        NavSurface.Background=Sheet(false);
        ThumbShape.Background=Sheet(true);
        ThumbShape.BorderBrush=NavSurface.BorderBrush=Divider;
        NavRule.Background=Divider;
        NavTop.Foreground=NavRefresh.Foreground=NormalInk;
        _paintedSection=-1;
        PaintNavSelection();
    }

    private void PaintNavSelection()
    {
        for(int i=0;i<_navItems.Count;i++){
            if (_paintedSection>=0 && (_paintedSection==_navIndex || i!=_paintedSection && i!=_navIndex)) continue;
            bool selected=_navIndex==i;
            var b=_navItems[i];var dot=_navMarks[i];
            var mark=(FontIcon)dot.Child;
            var fill=(Border)b.Content;
            var label=(TextBlock)((StackPanel)fill.Child).Children[1];
            b.Foreground=selected?PillText:NormalInk;
            fill.Background=selected?ActivePill:null;
            label.FontWeight=selected?Microsoft.UI.Text.FontWeights.SemiBold:Microsoft.UI.Text.FontWeights.Normal;
            ((Grid)NavDots.Children[i]).Height=selected?22:11;
            dot.Width=dot.Height=selected?22:6;
            dot.CornerRadius=new CornerRadius(selected?11:3);
            dot.Background=selected?ActivePill:Muted;
            mark.Foreground=PillText;
            mark.Visibility=Show(selected);
            AutomationProperties.SetName(b, _sections[i].Name+(selected?"，当前分区":""));
        }
        _paintedSection=_navIndex;
        AutomationProperties.SetName(NavThumb,"天气导航，"+_sections[_navIndex].Name+"，按 F6 展开");
        AutomationProperties.SetName(SmallNav,"天气导航，"+_sections[_navIndex].Name+(_navOpen?"，按下收起":"，按下展开"));
    }

    private void ToggleWeatherNav(bool keyboard)
    {
        if(_navOpen) CloseWeatherNav(keyboard);
        else OpenWeatherNav(keyboard,true);
    }

    private void OpenWeatherNav(bool keyboard,bool click)
    {
        if(_closed || !NavReady || _navOpen || _options.IsOpen || _places.IsOpen ||
            _dayPopup.IsOpen || _wardrobe.IsOpen || SceneMenu.IsOpen || SkyPicker.IsDropDownOpen)return;
        StopNavTimers();
        if(!click && Search.IsSuggestionListOpen)return;
        DismissSearch();
        _navReturn=SearchFocused()?null:FocusManager.GetFocusedElement(Root.XamlRoot) as Control;
        _navOpen=true;_navKeyboard=keyboard;_navByClick=click;
        TraceNavigation($"open keyboard={keyboard} click={click}");
        NavThumb.Visibility=Visibility.Collapsed;
        WeatherNav.Visibility=Visibility.Visible;
        WeatherNav.Padding=new Thickness(6,0,0,0);
        NavSurface.Visibility=Visibility.Visible;
        PaintNavSelection();
        if(InteractiveMotion){
            var motion=Compositor.CreateScalarKeyFrameAnimation();
            motion.Target="Opacity";motion.Duration=TimeSpan.FromMilliseconds(125);
            motion.InsertKeyFrame(0,.45f);motion.InsertKeyFrame(1,1);
            NavSurface.StartAnimation(motion);
        }
        if (keyboard)
        {
            // On first open the collapsed rail has never measured any of its buttons.
            if (_navItems[_navIndex].ActualWidth <= 0) NavSurface.UpdateLayout();
            _navItems[_navIndex].Focus(FocusState.Keyboard);
        }
        DispatcherQueue.TryEnqueue(()=>{if(_navOpen)_navItems[_navIndex].StartBringIntoView();});
    }

    private void CloseWeatherNav(bool restore)
    {
        StopNavTimers();
        if(!_navOpen)return;
#if VERIFY
        TraceNavigation($"close restore={restore} caller={new System.Diagnostics.StackFrame(1, true).GetMethod()?.Name}");
#endif
        bool focusPanel=_navItems.Any(b=>b.FocusState!=FocusState.Unfocused) ||
            NavTop.FocusState!=FocusState.Unfocused || NavRefresh.FocusState!=FocusState.Unfocused;
        bool keyboard=_navKeyboard;
        _navOpen=false;_navByClick=false;_navKeyboard=false;
        NavThumb.Visibility=Visibility.Visible;
        if(restore || focusPanel || keyboard) {
            var back=restore?_navReturn:null;
            if(back==null || !back.IsLoaded || back.Visibility!=Visibility.Visible || !back.IsEnabled || !back.Focus(FocusState.Keyboard))
                (_navSmall?SmallNav:NavThumb).Focus(keyboard?FocusState.Keyboard:FocusState.Programmatic);
        }
        NavSurface.Visibility=Visibility.Collapsed;
        WeatherNav.Padding=new Thickness(0);
        WeatherNav.Visibility=Show(NavReady && !_navSmall);
        PaintNavSelection();
        _navReturn=null;
    }

    private void SelectNavSection(int index)
    {
        if(!NavReady || _closed || index<0 || index>=_sections.Count)return;
        DismissSearch();
        bool keyboard=_navKeyboard;
        _navHoverAfter=Environment.TickCount64+350;
        CloseWeatherNav(false);
        ++_forecastNavigation;
        if(index!=1 && _returnToHour!=null){
            _returnToHour=null;
            BackHour.Visibility=Visibility.Collapsed;
        }
        if(WeatherMap.InViewport && _sections[index].Anchor!=MapHost){
            var destination=NavOffset(index);
            var top=MapHost.TransformToVisual(Page).TransformPoint(new Point(0,0)).Y;
            if(top+MapHost.ActualHeight<=destination || top>=destination+Scroller.ViewportHeight)WeatherMap.Viewport(false);
        }
        var route=++_navSequence;
        _navTarget=_navPinned=_navIndex=index;
        PaintNavSelection();
        if(index==1 && RealDataTitle.Visibility!=Visibility.Visible)RevealForecastPanel(true);
        else Scroller.ChangeView(null,NavOffset(index),null,!InteractiveMotion);
        SettleNav(route,index,keyboard);
    }
    private async void SettleNav(long route,int index,bool keyboard)
    {
        // Layout can settle after a collapsed section or a lazily loaded card changes size.
        await Task.Delay(InteractiveMotion?410:40);
        if(_closed || _navSequence!=route || !NavReady)return;
        _navTarget=-1;
        var y=NavOffset(index);
        if(Math.Abs(y-Scroller.VerticalOffset)>3 && _navPinned==index)Scroller.ChangeView(null,y,null,true);
        if(keyboard && !_navOpen && !SearchFocused() && _navPinned==index){
            var focus=_sections[index].Focus?.Invoke();
            if(focus?.IsLoaded==true && focus.IsEnabled && focus.Visibility==Visibility.Visible)
                focus.Focus(FocusState.Keyboard);
            else (_navSmall?SmallNav:NavThumb).Focus(FocusState.Keyboard);
        }
        SyncWeatherNav();
        StopHiddenMap();QueueViewport();
    }
}
