using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.UI;
using Windows.System;
using System.Numerics;
using Oblivious.Core;
using Point=Windows.Foundation.Point;

namespace Oblivious;
public sealed partial class AtlasView:UserControl
{
    RegionalForecast forecast=null!;
    Atlas atlas=null!;
    readonly DispatcherTimer timer=new(){ Interval=TimeSpan.FromMilliseconds(570) };
    readonly List<TextBlock> placeValues=[];
    readonly List<Button> placeButtons=[];
    readonly List<Button> layerButtons=[];
    readonly List<FrameworkElement> normal=[],active=[];
    MapSample place=null!;
    int frame,layer;
    readonly DispatcherTimer breeze=new(){ Interval=TimeSpan.FromMilliseconds(55) };
    readonly Windows.UI.ViewManagement.UISettings prefs=new();
    bool card,folded,single,changing,initialized,queued,closed;
    uint? drag;
    Vector2 origin,last;
    bool moved;
    int End=>layer==RegionalForecast.Air && forecast.AirReady?forecast.LastAir:forecast.Times.Length-1;
    int First=>single?Array.FindIndex(forecast.Times,t=>t.Date==forecast.Times[frame].Date):0;
    int Last=>single?Math.Min(End,Array.FindLastIndex(forecast.Times,t=>t.Date==forecast.Times[frame].Date)):End;
    static Visibility Show(bool v)=>v?Visibility.Visible:Visibility.Collapsed;
    static SolidColorBrush ColorBrush(int v,byte alpha=255)=>new(Color.FromArgb(alpha,(byte)(v>>16),(byte)(v>>8),(byte)v));
    static string Week(DateTime t)=>"周"+"日一二三四五六"[(int)t.DayOfWeek];
    static void Describe(FrameworkElement e,string s){
        AutomationProperties.SetName(e,s);ToolTipService.SetToolTip(e,s);
    }
    internal event Action<bool>? ExpandRequested;
    internal event Action? RetryRequested;
    internal Control NavigationTarget=>initialized?Expand:Again.Visibility==Visibility.Visible?Again:Expand;
    internal bool HasForecast=>initialized;
    internal bool Expanded=>!card;
    internal RegionalForecast? Region=>initialized?forecast:null;
    internal int SelectedLayer=>layer;
    internal int SelectedFrame=>frame;
    internal string SelectedName=>initialized?place.name:"";
    internal bool Running=>timer.IsEnabled||breeze.IsEnabled||eventTimer.IsEnabled;
    internal string Status=>initialized?city:LoadText.Text;
    internal bool InViewport=>visible;
    bool visible,airInFlight,fahrenheit;
    int generation;
    Feeds feeds=null!;
    // The displayed forecast remains usable while a same-city replacement is pending
    // or has failed. Cancel its layer operations when this forecast is actually retired.
    CancellationTokenSource? regionLifetime;
    CancellationToken token => regionLifetime?.Token ?? new CancellationToken(true);
    void RetireRegion()
    {
        ++generation;
        var old=regionLifetime;
        regionLifetime=null;
        old?.Cancel();
        old?.Dispose();
        ClearOverlays();
    }
    string city="";
    public AtlasView()
    {
        InitializeComponent();
        Body.CornerRadius=new(16);
        card=true;
        Expand.IsEnabled=false;
        Scene.Visibility=Rail.Visibility=Visibility.Collapsed;
        Again.Click+=(_,_)=>RetryRequested?.Invoke();
        RetryMap.Click+=(_,_)=>RetryRequested?.Invoke();
        Root.Loaded+=(_,_)=>{if(initialized)Adapt();};
        Root.SizeChanged+=(_,_)=>{if(initialized)Adapt();};
        Scene.SizeChanged+=(_,_)=>{if(initialized){Controls();Redraw();}};
        Foot.SizeChanged+=(_,_)=>Redraw();
        breeze.Tick+=(_,_)=>{if(!closed && visible && initialized && Animate)DrawFlow();else breeze.Stop();};
    }
    partial void InitOverlays();
    partial void ClearOverlays();
    partial void PauseOverlays();
    partial void OverlayPlaceChanged();
    partial void ClearSelectedOverlay();
    partial void AdjustOverlay();
    internal void Clear(string title)
    {
        SetPlay(false); breeze.Stop();
        RetireRegion();
        drag=null;initialized=false;airInFlight=false;recreateMap=windFallback=false;
        Surface.Source=null;windLayer?.Dispose();windLayer=null;
        atlas?.Dispose(); atlas=null!;forecast=null!;place=null!;
        Places.Children.Clear();placeButtons.Clear();placeValues.Clear();
        MapLoading.Visibility=Visibility.Visible;
        Scene.Visibility=Rail.Visibility=Again.Visibility=Visibility.Collapsed;
        Heading.Visibility=Visibility.Visible;
        Expand.IsEnabled=false;
        MapBusy.IsActive=false;
        Search.Text=""; Search.ItemsSource=null; Search.IsSuggestionListOpen=false;
        layer=frame=0;single=false;folded=false;
        city=title;
        regionFailed=false;
        LoadText.Text="查看 "+title+" 周边的逐时天气";
        Subtitle.Text=title;
        Notice("");
    }
    internal void LoadingState(bool busy,string? error=null)
    {
        if(closed)return;
        if(initialized){
            regionFailed=!busy && error!=null;
            if(busy)Notice("正在更新…");
            else if(error!=null)Notice("更新失败，保留上一批地图  ·  "+Saved.Text,true);
            return;
        }
        MapBusy.IsActive=busy && visible;
        LoadText.Text=busy?"正在载入 "+city+" 周边的天气网格":error??"天气地图暂不可用";
        Again.Visibility=Show(!busy);
    }
    internal void Present(RegionalForecast next,Feeds service,CancellationToken stop,bool useF)
    {
        if(closed || stop.IsCancellationRequested)return;
        // The loading and retry controls work independently of the interactive layers.
        if (layerButtons.Count == 0)
        {
            BuildLayers();
            BindActions();
            InitOverlays();
        }
        var camera=initialized?atlas.Center:Vector2.Zero;
        float zoom=initialized?atlas.Scale:0;
        int target=initialized?Array.IndexOf(next.Epochs,forecast.Epochs[frame]):-1;
        var last=initialized?place:null;
        var updated=new Atlas(next){Fahrenheit=useF};
        if(zoom>0)updated.Restore(camera,zoom);
        SetPlay(false);breeze.Stop();windLayer?.Hide();RetireRegion();
        regionLifetime=new();
        feeds=service;fahrenheit=useF;
        atlas?.Dispose(); atlas=updated; recreateMap=false;
        forecast=next; initialized=true;airInFlight=false;regionFailed=false;
        city=forecast.Region.City.Name;
        frame=target<0?next.Initial:target;
        place=last?.name=="地图选点"?forecast.Pin(last.lon,last.lat):next.Cities.FirstOrDefault(q=>q.name==last?.name)??next.Cities[0];
        Places.Children.Clear();placeButtons.Clear();placeValues.Clear();
        BuildPlaces();
        MapBusy.IsActive=false;
        Expand.IsEnabled=true;
        MapLoading.Visibility=Visibility.Collapsed;
        Scene.Visibility=Visibility.Visible;
        Districts.Visibility=Show(forecast.Region.Districts.Count>0);
        AutomationProperties.SetName(Hit,city+" 天气地图。方向键切换时间，空格播放，加减号缩放，Home 复位。");
        SetLayer(layer);
        Adapt();
    }
    bool animations=true;
    bool darkShell, highContrast;
    double textScale=1;
    bool LightDock => card && !darkShell;
    SolidColorBrush SystemInk(Windows.UI.ViewManagement.UIElementType type)=>new(prefs.UIElementColor(type));
    SolidColorBrush MapText=>SystemInk(Windows.UI.ViewManagement.UIElementType.WindowText);
    SolidColorBrush MapBase=>SystemInk(Windows.UI.ViewManagement.UIElementType.Window);
    SolidColorBrush MapSelected=>SystemInk(Windows.UI.ViewManagement.UIElementType.Highlight);
    SolidColorBrush MapSelectedText=>SystemInk(Windows.UI.ViewManagement.UIElementType.HighlightText);

    internal void Appearance(bool useF,bool motion,bool dark,bool contrast,double scale){
        if(closed)return;
        if(animations!=motion){animations=motion;Redraw();}
        bool restyle=(darkShell,highContrast,textScale)!=(dark,contrast,scale);
        darkShell=dark;highContrast=contrast;textScale=scale;
        if(!initialized)return;
        if(restyle)RefreshLayerStyles();
        if(fahrenheit==useF)return;
        fahrenheit=atlas.Fahrenheit=useF;
        LegendBar();UpdateInfo();
    }
    internal void RefreshLayerStyles()
    {
        if (closed || !initialized) return;
        _dockStyle = null;
        _lastTick = -1;
        _ticksFor = null;
        _legendFor = null;
        StyleLayers();
        Adapt();
    }

    private (bool Light,bool Contrast)? _dockStyle;
    void StyleDock(){
        bool light=LightDock;
        if(_dockStyle==(light,highContrast))return;
        _dockStyle=(light,highContrast);
        TimeDock.RequestedTheme=light?ElementTheme.Light:ElementTheme.Dark;
        TimeDock.Background=highContrast?MapBase:light?ColorBrush(0xFFFFFF,249):ColorBrush(0x1A1F2C,245);
        Moment.Foreground=highContrast?MapText:ColorBrush(light?0x353136:0xFFDA57);
        Play.Background=highContrast?MapSelected:ColorBrush(light?0x232527:0xFFDB5D);
        Play.Foreground=highContrast?MapSelectedText:ColorBrush(light?0xFFFFFF:0x202431);
        _ticksFor=null;
    }
    void StyleLayers(){
        for(int i=0;i<layerButtons.Count;i++){
            bool selected=i==layer;
            var b=layerButtons[i];
            var tile=(Border)active[i];
            var row=(StackPanel)tile.Child;
            b.Background=selected?(highContrast?MapSelected:ColorBrush(0xFFDA56)):ColorBrush(0,0);
            ((Microsoft.UI.Xaml.Shapes.Path)normal[i]).Stroke=highContrast?MapText:ColorBrush(0xFFFFFF);
            ((Microsoft.UI.Xaml.Shapes.Path)row.Children[0]).Stroke=highContrast?MapSelectedText:ColorBrush(0x24242B);
            b.Foreground=selected?(highContrast?MapSelectedText:ColorBrush(0x1D2029)):(highContrast?MapText:ColorBrush(0xFAFBFF));
            AutomationProperties.SetItemStatus(b,selected?"已选择":"");
        }
    }
    internal void Viewport(bool value){
        if(visible==value||closed)return;
        visible=value;
        if(!value){
            SetPlay(false);breeze.Stop();PauseOverlays();MapBusy.IsActive=false;
            windLayer?.Hide();drag=null;
        }else if(initialized){ResumeOverlays();Redraw();}
    }
    internal void DisposeView(){
        if(closed)return;
        Viewport(false);Clear("");closed=true;
    }
    internal void ExpandedState(bool full){
        if(!initialized)return;
        card=!full; SetPlay(false);EventPlayback(false);Search.IsSuggestionListOpen=false;
        Adapt();
    }
    internal void FocusInMap()=>Hit.Focus(FocusState.Programmatic);
    internal bool CloseFloating(){
        if(LayerMenu.IsOpen){LayerMenu.Hide();return true;}
        if(EventChoice.IsDropDownOpen){EventChoice.IsDropDownOpen=false;return true;}
        if(Search.IsSuggestionListOpen){Search.IsSuggestionListOpen=false;return true;}
        if(Picker.IsDropDownOpen){Picker.IsDropDownOpen=false;return true;}
        return false;
    }
    bool regionFailed;
    void Notice(string text,bool retry=false){
        if(closed)return;
        if(text.Length==0 && regionFailed && extra==null){
            text="更新失败，保留上一批地图  ·  "+Saved.Text;
            retry=true;
        }
        RetryMap.Visibility=Show(retry);
        LayerNote.IsHitTestVisible=retry;
        LayerMessage.Text=text;LayerNote.Visibility=Show(text.Length>0);
    }
    async Task EnsureAir(){
        if(airInFlight || !initialized || forecast.AirReady)return;
        airInFlight=true;
        var current=forecast; int turn=generation;
        var stop=token;
        Notice("正在加载 CAMS 空气质量预报…");
        try{
            var data=await feeds.AirGridAsync(current,stop);
            if(closed || turn!=generation || stop.IsCancellationRequested)return;
            current.SetAir(data.Values,data.Stale);
            if(!current.AirReady)throw new InvalidDataException();
            if(place.name=="地图选点")place=forecast.Pin(place.lon,place.lat);
            if(layer==RegionalForecast.Air && extra==null){
                atlas.Invalidate();Notice("");
                SetLayer(RegionalForecast.Air);
            }
        }catch(Exception ex)when(Feeds.Recoverable(ex)){
            if(!closed && turn==generation && extra==null && layer==RegionalForecast.Air && !stop.IsCancellationRequested)
                Notice("空气质量网格暂不可用，重选本图层可重试");
        }finally{if(turn==generation)airInFlight=false;}
    }
    void BuildPlaces(){
        foreach(var item in forecast.Cities){
            var b=new Button{Style=(Style)Application.Current.Resources["SubtleButtonStyle"],HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(10,8,10,8),CornerRadius=new(7)};
            var grid=new Grid();
            grid.Children.Add(new TextBlock{Text=item.name,MaxWidth=131,HorizontalAlignment=HorizontalAlignment.Left,TextTrimming=TextTrimming.CharacterEllipsis});
            var t=new TextBlock{HorizontalAlignment=HorizontalAlignment.Right,FontWeight=Microsoft.UI.Text.FontWeights.SemiBold};
            grid.Children.Add(t); b.Content=grid;b.Click+=(_,_)=>Select(item,true);
            Places.Children.Add(b); placeValues.Add(t); placeButtons.Add(b);
        }
    }
    void BuildLayers(){
        for(int i=0;i<Layer.List.Length;i++){
            int index=i;
            var b=new Button{Style=(Style)Application.Current.Resources["ForecastCell"],Height=36,CornerRadius=new(6),Padding=new(0)};
            Describe(b,Layer.List[i].Title);
            b.Click+=(_,_)=>SetLayer(index);
            layerButtons.Add(b);Layers.Children.Add(b);
            normal.Add(MapSymbols.Create(i,false));
            var group=new StackPanel{Orientation=Orientation.Horizontal,Spacing=6};
            group.Children.Add(MapSymbols.Create(i,true));
            group.Children.Add(new TextBlock{Text=Layer.List[i].Title,FontSize=13,FontWeight=Microsoft.UI.Text.FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
            group.HorizontalAlignment=HorizontalAlignment.Center;group.VerticalAlignment=VerticalAlignment.Center;
            active.Add(new Border{Child=group,CornerRadius=new(6),Height=34,Width=62+Layer.List[i].Title.Length*12});
        }
        Picker.ItemsSource=Layer.List.Select(l=>l.Title).ToArray();
    }
    void BindActions(){
        Picker.SelectionChanged+=(_,_)=>{ if(!changing && Picker.SelectedIndex>=0)SetLayer(Picker.SelectedIndex); };
        Wind.Click+=(_,_)=>Redraw();Districts.Click+=(_,_)=>Redraw();
        HideRail.Click+=(_,_)=>{folded=!folded;Adapt();};
        ToCard.Click+=(_,_)=>SetCard(true); Back.Click+=(_,_)=>SetCard(true);
        Big.Click+=(_,_)=>SetCard(false); Expand.Click+=(_,_)=>SetCard(false);
        Day.Click+=(_,_)=>Range(true);Ten.Click+=(_,_)=>Range(false);
        Now.Click+=(_,_)=>{SetPlay(false);frame=Math.Min(forecast.Initial,End);Range(single);};
        Play.Click+=(_,_)=>SetPlay(!timer.IsEnabled);
        timer.Tick+=(_,_)=>Step(1);
        Time.ValueChanged+=(_,e)=>{
            if(initialized&&!changing){SetPlay(false);frame=(int)Math.Round(e.NewValue);UpdateInfo();}
        };
        Plus.Click+=(_,_)=>Zoom(1.35f);Minus.Click+=(_,_)=>Zoom(1/1.35f);
        Home.Click+=(_,_)=>{atlas.Reset(); Redraw();};
        Hit.PointerPressed+=(_,e)=>{
            var p=e.GetCurrentPoint(Hit);
            if(!initialized||Mode==AtlasMode.Storms||!p.Properties.IsLeftButtonPressed||drag.HasValue)return;
            if(!Hit.CapturePointer(e.Pointer))return;
            Hit.Focus(FocusState.Pointer);Search.IsSuggestionListOpen=false;
            drag=p.PointerId;origin=last=p.Position.ToVector2();moved=false;e.Handled=true;
        };
        Hit.PointerMoved+=(_,e)=>{
            var p=e.GetCurrentPoint(Hit);if(drag!=p.PointerId)return;
            var pos=p.Position.ToVector2();
            if(!moved&&Vector2.Distance(pos,origin)<4)return;
            moved=true;atlas.Pan(pos-last);last=pos;Redraw();e.Handled=true;
        };
        Hit.PointerReleased+=(_,e)=>{
            var p=e.GetCurrentPoint(Hit);if(drag!=p.PointerId)return;
            drag=null;Hit.ReleasePointerCapture(e.Pointer);
            if(!moved)Select(atlas.Pick(p.Position.ToVector2()),false);
            e.Handled=true;
        };
        Hit.PointerCaptureLost+=(_,e)=>{if(drag==e.Pointer.PointerId)drag=null;};
        Hit.PointerWheelChanged+=(_,e)=>{
            if(card || !initialized || Mode==AtlasMode.Storms)return;
            var p=e.GetCurrentPoint(Hit);
            Zoom((float)Math.Pow(1.21,p.Properties.MouseWheelDelta/120.0),p.Position.ToVector2());e.Handled=true;
        };
        Search.TextChanged+=(s,e)=>{
            if(!initialized || e.Reason!=AutoSuggestionBoxTextChangeReason.UserInput)return;
            var names=Matches(s.Text).Select(p=>p.name).ToArray();
            s.ItemsSource=names;s.IsSuggestionListOpen=names.Length>0;
        };
        Search.QuerySubmitted+=(s,e)=>Submit(e.ChosenSuggestion as string??e.QueryText);
        Root.KeyDown+=(_,e)=>{
            if(e.Key==VirtualKey.Escape&&!card){
                if(!CloseFloating())SetCard(true);
                e.Handled=true;
            }
        };
        Hit.KeyDown+=(_,e)=>{
            if(!initialized||HandleExtraKey(e))return;
            switch(e.Key){
                case VirtualKey.Left:SetPlay(false);Step(-1);break;
                case VirtualKey.Right:SetPlay(false);Step(1);break;
                case VirtualKey.Space:SetPlay(!timer.IsEnabled);break;
                case VirtualKey.Add:case (VirtualKey)187:Zoom(1.35f);break;
                case VirtualKey.Subtract:case (VirtualKey)189:Zoom(1/1.35f);break;
                case VirtualKey.Home:atlas.Reset();Redraw();break;
                default:return;
            }
            e.Handled=true;
        };
    }
    IEnumerable<MapSample> Matches(string s)=>string.IsNullOrWhiteSpace(s)?[]:forecast.Cities.Where(c=>c.name.Contains(s.Trim(),StringComparison.Ordinal));
    void Submit(string s){
        Search.IsSuggestionListOpen=false;
        var match=Matches(s).FirstOrDefault();
        if(match==null){ Search.Text="";Search.PlaceholderText="未找到附近地点";return; }
        Select(match,true);
        Search.Text="";Search.PlaceholderText="搜索附近地点";Hit.Focus(FocusState.Programmatic);
    }
    void Select(MapSample p,bool center){
        place=p; if(center)atlas.Focus(place);OverlayPlaceChanged();
        UpdateInfo();
    }
    void SetCard(bool value){
        if(initialized && value!=card)ExpandRequested?.Invoke(!value);
    }
    void Adapt(){
        bool wide=Root.ActualWidth>=950 && textScale<=1.45;
        StyleDock();
        Heading.Visibility=Show(card);Body.Margin=new(0);
        Body.CornerRadius=card?new(16):new(0);
        bool showRail=!card && wide && !folded;
        Rail.Visibility=Show(showRail);
        if(showRail)UpdatePlaceRows();
        HideDock.Visibility=Show(!card&&wide);
        HideGlyph.Glyph=folded?"\uE76C":"\uE76B";
        CloseFrame.Visibility=Show(!card&&(!wide||folded));
        MiniOpen.Visibility=Show(card);
        Search.Visibility=Show(!card);
        Search.IsSuggestionListOpen=false;
        Controls();Redraw();
    }
    void Controls(){
        if(!initialized||closed)return;
        double w=Scene.ActualWidth;
        bool strip=w>=(card?714:878) && textScale<=1.2 && !highContrast,slim=w<560;
        ToolFrame.Visibility=Show(strip);Picker.Visibility=Show(!strip);
        Picker.Width=138+Math.Ceiling(78*(textScale-1));
        Search.Width=Math.Clamp(w-(strip?628:w<521?229:318)-(Picker.Width-138),120,244);
        Search.Visibility=Show(!card&&w>=380 && extra==null && (textScale<=1.25 || w>=660));
        Legend.Width=w<405?195:w<570?227:276;
        Options.Visibility=Show(w>604*textScale);
        var region=forecast.Region;
        bool air=layer==RegionalForecast.Air;
        var missing=air && !forecast.AirReady;
        var stale=forecast.Stale || air && forecast.AirStale;
        var captured=TimeZoneInfo.ConvertTime(forecast.Captured,TimeZoneInfo.FindSystemTimeZoneById(region.Zone));
        Saved.Text=(stale?"缓存  ·  ":"获取  ·  ")+captured.ToString("M/d HH:mm")+" 当地";
        bool stacked=Root.ActualWidth<430*textScale;
        Grid.SetRow(Subtitle,stacked?1:0);
        Grid.SetColumn(Subtitle,stacked?0:1);
        Grid.SetColumnSpan(Subtitle,stacked?3:1);
        Subtitle.Margin=stacked?new(0,4,0,0):new(16,0,8,0);
        Subtitle.Text=Root.ActualWidth<445 && !stacked?city:city+"  ·  "+Saved.Text;
        bool twoLines=w<90+156*textScale;
        Grid.SetColumn(SpanPicker,twoLines?0:1);
        Grid.SetRow(SpanPicker,twoLines?1:0);
        SpanPicker.HorizontalAlignment=HorizontalAlignment.Right;
        Now.Visibility=Show(w>520*textScale);
        ResetBox.Visibility=Show(Scene.ActualHeight>448);
        PlayRow.ColumnSpacing=slim?6:12;
        TimeDock.Padding=slim?new(7,7,7,7):new(12,9,12,9);
        Foot.Margin=slim?new(9,0,9,7):new(18,0,18,9);
        var attribution=(region.HasDetailed || region.Districts.Count>0?"© OpenStreetMap 贡献者  ·  ":"")+"Natural Earth  ·  "+(air?"CAMS / ":"")+"Open-Meteo";
        Attribution.Text=(w<670?"":city+"  ·  "+(stale?"缓存  ·  ":"")+"网格插值  ·  ")+attribution;
        ToolTipService.SetToolTip(Attribution,city+"  ·  "+Saved.Text+"  ·  "+region.Zone+"\n"+attribution);
        Ten.Content=missing?"多日":(forecast.Times[End].Date-forecast.Times[0].Date).Days+1+" 天";
        Play.IsEnabled=!missing;Time.IsEnabled=!missing;
        LegendBar();Timeline();UpdateClock();AdjustOverlay();
    }
    void SetLayer(int index){
        if(!initialized||closed||index<0||index>=Layer.List.Length)return;
        ClearSelectedOverlay();
        SetPlay(false);Notice("");
        layer=index;changing=true;Picker.SelectedIndex=index;changing=false;
        for(int i=0;i<layerButtons.Count;i++){
            var b=layerButtons[i];bool selected=i==index;
            b.Content=selected?active[i]:normal[i]; b.Width=selected?64+Layer.List[i].Title.Length*12:36;
            AutomationProperties.SetHelpText(b,selected?"已选择":"切换图层");
        }
        StyleLayers();
        Wind.IsChecked=layer==2;
        frame=Math.Min(frame,End);
        Range(single);
        Controls();
        if(layer==RegionalForecast.Air && !forecast.AirReady)_=EnsureAir();
    }
    (int Layer,bool Fahrenheit,double Scale,double Width)? _legendFor;
    void LegendBar(){
        var key=(layer,fahrenheit,textScale,Legend.Width);
        if(_legendFor==key)return;
        _legendFor=key;
        var l=Layer.List[layer]; LegendUnit.Text=l.UnitFor(fahrenheit);
        var fill=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
        LegendLabels.Children.Clear();LegendLabels.ColumnDefinitions.Clear();
        // Keep each tick at its actual colour stop even when we omit labels at large text sizes.
        int last=l.Stops.Length-1;
        for(int i=0;i<last*2;i++)LegendLabels.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
        var labels=l.Stops.Select(v=>l.Convert(v,fahrenheit).ToString("0.#")).ToArray();
        double pitch=(labels.Max(t=>t.Length)*6.5+6)*textScale;
        int stride=Math.Clamp((int)Math.Ceiling(pitch*last/Legend.Width),1,last);
        for(int i=0;i<=last;i++){
            fill.GradientStops.Add(new GradientStop{Color=l.At(l.Stops[i]),Offset=(double)i/last});
            if(i!=0 && i!=last && (i%stride!=0 || last-i<stride))continue;
            var t=new TextBlock{Text=labels[i],FontSize=11,
                HorizontalAlignment=i==0?HorizontalAlignment.Left:i==last?HorizontalAlignment.Right:HorizontalAlignment.Center};
            int span=Math.Min(last,stride);
            Grid.SetColumn(t,Math.Clamp(2*i-span,0,2*(last-span)));
            Grid.SetColumnSpan(t,2*span);
            LegendLabels.Children.Add(t);
        }
        AutomationProperties.SetName(Legend,l.Title+"，"+string.Join("、",labels)+" "+LegendUnit.Text);
        Gradient.Background=fill;
    }
    void SetPlay(bool on){
        on=on && initialized && visible && Play.IsEnabled;
        if(on)timer.Start();else timer.Stop();
        PlayGlyph.Glyph=on?"\uE769":"\uE768";Describe(Play,on?"暂停":"播放");
    }
    void Range(bool day){
        if(!initialized)return;
        single=day;changing=true;
        Day.IsChecked=day;Ten.IsChecked=!day;
        Time.Minimum=0;Time.Maximum=Last;Time.Minimum=First;Time.Value=frame;
        changing=false;Timeline();UpdateInfo();
    }
    void Step(int amount){
        if(!initialized || !Play.IsEnabled)return;
        int start=First,count=Last-start+1;
        frame=start+((frame-start+amount+count)%count);
        changing=true;Time.Value=frame;changing=false;UpdateInfo();
    }
    (int Generation,bool Single,int First,int Last,int Count,bool Weekdays)? _ticksFor;
    int _lastTick=-1;
    SolidColorBrush _tickInk=null!,_tickSelected=null!;
    void Timeline(){
        bool small=Scene.ActualWidth<610*textScale;
        bool weekdays=Scene.ActualWidth>805*textScale;
        int days=(forecast.Times[End].Date-forecast.Times[0].Date).Days+1;
        int n=single?Math.Min(Last-First+1,small?4:8):Math.Min(days,small?5:10);
        n=Math.Min(n,Math.Max(2,(int)((Scene.ActualWidth-72)/((single?42:weekdays?69:34)*textScale))));
        var key=(generation,single,First,Last,n,weekdays);
        if(_ticksFor==key)return;
        _ticksFor=key;
        _lastTick=-1;
        _tickInk=highContrast?MapText:ColorBrush(LightDock?0x555F70:0xBFCCDB);
        _tickSelected=highContrast?MapText:ColorBrush(LightDock?0x141827:0xFFDF63);
        Ticks.Children.Clear();Ticks.ColumnDefinitions.Clear();
        for(int i=0;i<n;i++){
            var d=single?forecast.Times[First+i*(Last-First+1)/n]:forecast.Times[0].Date.AddDays(i*days/n);
            Ticks.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            string label=single?d.ToString("HH:mm"):d.Day+"日"+(weekdays?" "+Week(d):"");
            var t=new TextBlock{Text=label,FontSize=12,Foreground=_tickInk,HorizontalAlignment=HorizontalAlignment.Left};
            Grid.SetColumn(t,i);Ticks.Children.Add(t);
        }
    }
    void UpdateClock(){
        var d=forecast.Times[frame];
        Moment.Text=Scene.ActualWidth<536*textScale?$"{d:MM/dd HH:mm}":$"{d:M月d日}  {Week(d)}  {d:HH:mm}   ·   {Layer.List[layer].Title}";
        AutomationProperties.SetName(Time,forecast.Region.Zone+" 当地时间 "+Moment.Text);
        if(Ticks.Children.Count==0)return;
        int index=(frame-First)*Ticks.Children.Count/(Last-First+1);
        if(index==_lastTick)return;
        if(_lastTick>=0){
            var previous=(TextBlock)Ticks.Children[_lastTick];
            previous.Foreground=_tickInk;
            previous.FontWeight=Microsoft.UI.Text.FontWeights.Normal;
        }
        var selected=(TextBlock)Ticks.Children[index];
        selected.Foreground=_tickSelected;
        selected.FontWeight=Microsoft.UI.Text.FontWeights.SemiBold;
        _lastTick=index;
    }
    void UpdateInfo(){
        UpdateClock();
        var current=Layer.List[layer];var d=forecast.Times[frame];
        CityLayer.Text=current.Title;PointName.Text=place.name;
        PointInfo.Text=$"{(place.name=="地图选点"?"网格插值":"代表点")}  {Math.Abs(place.lat):0.00}°{(place.lat>=0?"N":"S")}   {Math.Abs(place.lon):0.00}°{(place.lon>=0?"E":"W")}";
        Reading.Text=current.Number(place.data[layer][frame],fahrenheit);Unit.Text=current.UnitFor(fahrenheit);
        PointTime.Text=$"{d:M月d日 HH:mm}  ·  "+(layer switch {1=>"此前一小时降水",8=>"此前一小时降雪",9=>"CAMS 空气质量",_=>current.Title});
        TextBlock[] keys=[K0,K1,K2],vals=[V0,V1,V2];
        int k=0;
        foreach(int i in new[]{0,1,2,4}){
            if(i==layer)continue;
            keys[k].Text=Layer.List[i].Title;vals[k].Text=Layer.List[i].Text(place.data[i][frame],fahrenheit);if(++k==3)break;
        }
        if(Rail.Visibility==Visibility.Visible)UpdatePlaceRows();
        Redraw();
    }
    void UpdatePlaceRows(){
        var current=Layer.List[layer];
        var background=highContrast?MapBase:ColorBrush(0,0);
        var selected=highContrast?MapSelected:ColorBrush(0xFFFFFF,29);
        var ink=highContrast?MapText:ColorBrush(0xE3EBFA);
        var selectedInk=highContrast?MapSelectedText:ColorBrush(0xFFDA56);
        for(int i=0;i<forecast.Cities.Length;i++){
            var s=forecast.Cities[i];var b=placeButtons[i];
            placeValues[i].Text=current.Text(s.data[layer][frame],fahrenheit);
            b.Background=s==place?selected:background;
            b.Foreground=placeValues[i].Foreground=s==place?selectedInk:ink;
            AutomationProperties.SetName(b,s.name+" "+current.Title+" "+placeValues[i].Text);
        }
    }
    void Zoom(float factor,Vector2? pixel=null){atlas.Zoom(factor,pixel); Redraw();}
    bool Animate=>visible && initialized && animations && extra==null && !windFallback && Wind.IsChecked==true && prefs.AnimationsEnabled && Options.Visibility==Visibility.Visible;
    WindSprites? windLayer;
    bool windFallback, recreateMap;
    internal void InvalidateGraphics()
    {
        if (closed || !initialized) return;
        SetPlay(false);
        breeze.Stop();
        windLayer?.Dispose();
        windLayer = null;
        windFallback = false;
        Surface.Source = null;
        recreateMap = true;
        // A hidden map recreates its surfaces when it returns to the viewport.
        Redraw();
    }
    private void RestoreGraphics()
    {
        var previous = atlas;
        var next = new Atlas(forecast) { Fahrenheit = fahrenheit, Overlay = previous.Overlay };
        if (previous.Scale > 0) next.Restore(previous.Center, previous.Scale);
        atlas = next;
        previous.Dispose();
        recreateMap = false;
    }
    void DrawFlow(bool refresh=false){
        if(!initialized || !visible || closed || Scene.ActualWidth<1 || Scene.ActualHeight<1 || atlas.Scale<=0)return;
#if VERIFY
        var start=System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        try{
            windLayer??=new(Flow);
            if(refresh)windLayer.Refresh(atlas,frame,layer==1);
            windLayer.Animate(Environment.TickCount64*.001);
        }catch(Exception e)when(e is System.Runtime.InteropServices.COMException or InvalidOperationException){
            windFallback=true;windLayer?.Hide();breeze.Stop();
            if (!WeatherGraphics.ReportLoss(atlas.Device,e)) Redraw();
        }
#if VERIFY
        FlowCosts.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
#endif
    }
    partial void OnDraw(double ms);
    internal void Redraw(){
        if(queued||closed||!initialized||!visible)return;
        queued=DispatcherQueue.TryEnqueue(()=>{
            queued=false;
            if(closed||!visible||!initialized||Scene.ActualWidth<1||Scene.ActualHeight<1||Root.XamlRoot==null)return;
            var start=System.Diagnostics.Stopwatch.GetTimestamp();
            try{
            if (recreateMap) RestoreGraphics();
            Surface.Source=atlas.Draw((float)Scene.ActualWidth,(float)Scene.ActualHeight,DisplayMetrics.DrawingDpi(Root.XamlRoot),layer,frame,place,Wind.IsChecked==true && !Animate,Districts.IsChecked==true,(float)Foot.ActualHeight+16);
            if(Animate){DrawFlow(true);if(Animate&&!breeze.IsEnabled)breeze.Start();}
            else {breeze.Stop(); windLayer?.Hide();}
            OnDraw(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }catch(Exception e)when(e is System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException){
                SetPlay(false);breeze.Stop();
                if (WeatherGraphics.ReportLoss(atlas.Device,e)) return;
                Notice("暂时无法绘制地图，请刷新后重试",true);
            }
        });
    }
}
