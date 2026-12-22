using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Oblivious.Core;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using Windows.System;

namespace Oblivious;
public sealed partial class AtlasView
{
    readonly DispatcherTimer eventTimer=new(){Interval=TimeSpan.FromMilliseconds(700)};
    readonly DispatcherTimer eventExpiry=new(){Interval=TimeSpan.FromSeconds(45)};
    CancellationTokenSource? eventStop;
    OverlayData? extra;
    AtlasMode Mode=>extra?.Mode??AtlasMode.Forecast;
    int batch,trackSerial;
    bool eventChanging,resumeExtra;
    long validUntil;
    record StepData(long Instant,byte[]? Pixels,double? Rate);
    StepData[] observations=[];
    int eventPosition,radarCount;
    bool stormArchive;
    StormEvent[] storms=[];
    WeatherWarning[] warnings=[];
    string eventNote="";
    static long Utc=>DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    static string TitleFor(AtlasMode mode)=>mode switch{
        AtlasMode.Radar=>"雷达回波", AtlasMode.Nowcast=>"短临外推",AtlasMode.Warnings=>"天气预警",
        AtlasMode.Storms=>"台风与热带气旋",AtlasMode.Lightning=>"闪电",_=>"专业图层"};
    string At(long unix,string format="M/d HH:mm")=>TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeSeconds(unix),
        TimeZoneInfo.FindSystemTimeZoneById(forecast.Region.Zone)).ToString(format);
    static string UtcDay(long unix)=>DateTimeOffset.FromUnixTimeSeconds(unix).ToString("yyyy/M/d");
    partial void InitOverlays(){
        // Sampled Universal Blue reflectivity stops, in 10 dBZ steps (RainViewer).
        static LinearGradientBrush ScaleKey(int[] colors){
            var ramp=new LinearGradientBrush{StartPoint=new Point(0,.5),EndPoint=new Point(1,.5)};
            for(int i=0;i<colors.Length;i++)ramp.GradientStops.Add(new GradientStop{Color=ColorBrush(colors[i]).Color,Offset=i/(colors.Length-1d)});
            return ramp;
        }
        RainScale.Background=ScaleKey([0x827B69,0xCEC087,0x00A3E0,0x005588,0xFFAA00,0xC10000,0xFF77FF,0xFFFFFF]);
        SnowScale.Background=ScaleKey([0xC7FFFF,0xBFFFFF,0x7FBFFF,0x4F8FFF,0x2F6FFF,0x0F4FFF,0x002FFF,0x000FFF]);
        for(int i=0;i<=7;i++){
            RadarLevels.ColumnDefinitions.Add(new ColumnDefinition());
            var label=new TextBlock{Text=(i*10).ToString(),FontSize=11,HorizontalAlignment=HorizontalAlignment.Center};
            Grid.SetColumn(label,i);RadarLevels.Children.Add(label);
        }
        RadarEntry.Click+=(_,_)=>_=OpenExtra(AtlasMode.Radar);
        NowcastEntry.Click+=(_,_)=>_=OpenExtra(AtlasMode.Nowcast);
        WarningEntry.Click+=(_,_)=>_=OpenExtra(AtlasMode.Warnings);
        StormEntry.Click+=(_,_)=>_=OpenExtra(AtlasMode.Storms);
        FlashEntry.Click+=(_,_)=>_=OpenExtra(AtlasMode.Lightning);
        WinterEntry.Click+=(_,_)=>SetLayer(RegionalForecast.Snow);
        AirEntry.Click+=(_,_)=>SetLayer(RegionalForecast.Air);
        ToForecast.Click+=(_,_)=>{SetLayer(layer);Adapt();Hit.Focus(FocusState.Programmatic);};
        EventReload.Click+=(_,_)=>_=OpenExtra(Mode);
        EventPlay.Click+=(_,_)=>EventPlayback(!eventTimer.IsEnabled);
        EventTime.ValueChanged+=(_,e)=>{
            if(eventChanging||observations.Length==0)return;
            EventPlayback(false);ShowExtraFrame((int)Math.Round(e.NewValue));
        };
        EventChoice.SelectionChanged+=(_,_)=>{
            if(!eventChanging && EventChoice.SelectedIndex>=0)_=ChooseEvent(EventChoice.SelectedIndex);
        };
        eventTimer.Tick+=(_,_)=>{if(!visible||!initialized)EventPlayback(false);else NextExtra(1);};
        eventExpiry.Tick+=(_,_)=>CheckExtraExpiry();
    }
    void CheckExtraExpiry(){
        if(visible && initialized && extra!=null && validUntil>0 && Utc>validUntil && !EventBusy.IsActive)
            _=OpenExtra(Mode);
    }
    void AbortEvents(){
        ++batch; ++trackSerial;
        var pending=eventStop;eventStop=null;
        pending?.Cancel();pending?.Dispose();eventTimer.Stop();eventExpiry.Stop();
    }
    partial void ClearOverlays(){
        AbortEvents();resumeExtra=false;extra=null;
        atlas?.RemoveExtra();
        eventChanging=true;
        EventChoice.ItemsSource=null;EventChoice.Visibility=Visibility.Collapsed;EventBusy.IsActive=false;
        RadarKey.Visibility=EventTimeline.Visibility=MainReturn.Visibility=EventDock.Visibility=Visibility.Collapsed;
        KeyStrip.Visibility=TimeDock.Visibility=Visibility.Visible;AdvancedCaption.Text="专业图层";
        observations=[];storms=[];warnings=[];radarCount=eventPosition=0;eventNote="";validUntil=0;
        eventChanging=false;EventPlayback(false);
    }
    partial void ClearSelectedOverlay(){
        if(extra==null)return;
        ClearOverlays();
        Adapt();
    }
    partial void PauseOverlays(){
        if(extra==null)return;
        EventPlayback(false);
        resumeExtra=EventBusy.IsActive;
        if(resumeExtra)AbortEvents();else eventExpiry.Stop();
    }
    void ResumeOverlays(){
        if(extra==null)return;
        if(resumeExtra){_=OpenExtra(Mode);return;}
        eventExpiry.Start();CheckExtraExpiry();
    }
    partial void OverlayPlaceChanged(){
        if(Mode is AtlasMode.Nowcast or AtlasMode.Warnings || Mode==AtlasMode.Radar && observations.Any(t=>t.Rate.HasValue)){
            _=OpenExtra(Mode);return;
        }
        if(Mode==AtlasMode.Radar && observations.Length>0)ShowExtraFrame(eventPosition);
    }
    partial void AdjustOverlay(){
        bool special=extra!=null;
        double w=Scene.ActualWidth;
        AdvancedCaption.Visibility=Show(w>520*textScale || special);
        ToForecast.Width=94+Math.Ceiling(58*(textScale-1));
        ToForecast.Height=Math.Max(36,Math.Ceiling(22*textScale));
        EventChoice.Width=w<560?145:199;
        RadarKey.Visibility=Show(Mode==AtlasMode.Radar && observations.Length>0 && extra?.IsForecast!=true && Scene.ActualHeight>450);
        if(!special){
            ZoomTools.Children[1].Visibility=Visibility.Visible;
            AutomationProperties.SetName(Hit,city+" 天气地图。左右键逐时，加减号缩放，空格播放或暂停。");
            return;
        }
        MainReturn.Visibility=EventDock.Visibility=Visibility.Visible;
        TimeDock.Visibility=KeyStrip.Visibility=Rail.Visibility=HideDock.Visibility=ToolFrame.Visibility=Picker.Visibility=Search.Visibility=Visibility.Collapsed;
        CloseFrame.Visibility=Show(!card);
        ZoomTools.Children[1].Visibility=Show(Mode!=AtlasMode.Storms);
        ResetBox.Visibility=Show(Mode!=AtlasMode.Storms && Scene.ActualHeight>448);
        AdvancedCaption.Text=TitleFor(Mode);
        Attribution.Text=Mode==AtlasMode.Storms?"Natural Earth  ·  GDACS":
            (forecast.Region.HasDetailed || forecast.Region.Districts.Count>0?"© OpenStreetMap 贡献者  ·  ":"")+"Natural Earth";
        ToolTipService.SetToolTip(Attribution,Attribution.Text);
        Subtitle.Text=Mode==AtlasMode.Storms?"全球  ·  GDACS":city+"  ·  "+forecast.Region.Zone;
        ToolTipService.SetToolTip(EventHeading,EventHeading.Text);
        AutomationProperties.SetName(Hit,TitleFor(Mode)+"。左右键逐帧，空格播放或暂停。");
    }
    bool HandleExtraKey(KeyRoutedEventArgs e){
        if(extra==null)return false;
        switch(e.Key){
            case VirtualKey.Left: EventPlayback(false);NextExtra(-1);break;
            case VirtualKey.Right:EventPlayback(false);NextExtra(1);break;
            case VirtualKey.Space: EventPlayback(!eventTimer.IsEnabled);break;
            default:return Mode==AtlasMode.Storms;
        }
        e.Handled=true;return true;
    }
    void EventPlayback(bool play){
        play=play && initialized && visible && extra!=null && observations.Length>1 && !EventBusy.IsActive;
        if(play) eventTimer.Start();else eventTimer.Stop();
        EventGlyph.Glyph=play?"\uE769":"\uE768";
        Describe(EventPlay,play?"暂停":"播放");
    }
    void NextExtra(int diff){
        if(observations.Length==0)return;
        ShowExtraFrame((eventPosition+diff+observations.Length)%observations.Length);
    }
    void Link(string label,string uri,bool second=false){
        var b=second?SecondSource:EventSource;
        b.Content=label;b.NavigateUri=new Uri(uri);b.Visibility=Visibility.Visible;
    }
    void EventText(string title,string message){
        EventHeading.Text=title;
        ToolTipService.SetToolTip(EventHeading,title);
        EventSummary.Text=message;
        AutomationProperties.SetName(EventSummary,message);
        ToolTipService.SetToolTip(EventSummary,message);
    }
    private async Task OpenExtra(AtlasMode mode)
    {
        if(!initialized || closed || mode==AtlasMode.Forecast || token.IsCancellationRequested)return;
        SetPlay(false);breeze.Stop();windLayer?.Hide();ClearOverlays();
        extra=atlas.Overlay=new(mode);Notice("");
        var scope=CancellationTokenSource.CreateLinkedTokenSource(token);
        eventStop=scope;
        int issued=batch;
        var ct=scope.Token;
        EventSource.Visibility=SecondSource.Visibility=Visibility.Collapsed;
        EventText(TitleFor(mode),"正在核对覆盖范围和有效时间…");
        EventBusy.IsActive=true;EventReload.IsEnabled=false;
        EventTime.IsEnabled=EventPlay.IsEnabled=false;
        Adapt();
        try{
            switch(mode){
                case AtlasMode.Radar:await LoadRadar(ct);break;
                case AtlasMode.Nowcast:await LoadForecastPoint(ct);break;
                case AtlasMode.Warnings:await LoadWarnings(ct);break;
                case AtlasMode.Storms:await LoadStorms(ct);break;
                case AtlasMode.Lightning:await LoadFlashes(ct);break;
            }
        }catch(Exception ex)when(Feeds.Recoverable(ex)||ex is System.Runtime.InteropServices.COMException){
            if(issued!=batch || ct.IsCancellationRequested)return;
            EventText(TitleFor(mode)+"  ·  数据未更新","本次查询未能取得有效资料，请稍后重试。其他图层可继续使用。");
#if VERIFY
            Probe.Write(mode+" extra error: "+ex);
#endif
        }finally{
            if(issued==batch && !closed){
                EventBusy.IsActive=false;EventReload.IsEnabled=true;
                EventTime.IsEnabled=EventPlay.IsEnabled=observations.Length>1;
                if(validUntil>0 && visible)eventExpiry.Start();
                Redraw();
            }
        }
    }
    static async Task<byte[]> DecodeTile(byte[] png,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        using var stream=new InMemoryRandomAccessStream();
        await stream.WriteAsync(png.AsBuffer());
        stream.Seek(0);
        var decoder=await BitmapDecoder.CreateAsync(BitmapDecoder.PngDecoderId,stream);
        if(decoder.PixelWidth!=512 || decoder.PixelHeight!=512)throw new InvalidDataException("雷达图块尺寸异常");
        var data=await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,
            new BitmapTransform(),ExifOrientationMode.IgnoreExifOrientation,ColorManagementMode.DoNotColorManage);
        ct.ThrowIfCancellationRequested();
        var bytes=data.DetachPixelData();
        if(bytes.Length!=512*512*4)throw new InvalidDataException();
        return bytes;
    }
    bool RadarCovers(double lon,double lat){
        if(extra?.Coverage is not {} mask)return false;
        int x=(int)Math.Floor(256+MapRegion.Wrap(lon-forecast.Region.X)*512/2.8125);
        int y=(int)Math.Floor(256+(forecast.Region.Y-MapRegion.Mercator(lat))*512/2.8125);
        return x is >=0 and <512 && y is >=0 and <512 && mask[(x+512*y)*4+3]<128;
    }
    private async Task LoadRadar(CancellationToken ct){
        Link("Weather data by RainViewer","https://www.rainviewer.com/");
        var area=forecast.Region;
        var mask=await DecodeTile(await feeds.RadarPngAsync(area,null,ct),ct);
        ct.ThrowIfCancellationRequested();
        extra!.Coverage=mask;
        bool any=false;
        for(int y=104;y<409 && !any;y++)for(int x=71;x<441;x++)
            if(mask[(y*512+x)*4+3]<128){any=true;break;}
        if(!any){
            EventText("雷达回波  ·  暂未覆盖","当前区域在站网覆盖之外。深色遮罩代表非覆盖区。");Redraw();return;
        }
        var frames=await feeds.RadarTimesAsync(ct);
        ct.ThrowIfCancellationRequested();
        var loaded=new List<StepData>();
        foreach(var item in frames.Reverse()){
            try{
                var bytes=await DecodeTile(await feeds.RadarPngAsync(area,item,ct),ct);
                ct.ThrowIfCancellationRequested();
                loaded.Add(new(item.Time,bytes,null));
                if(loaded.Count==1){
                    extra!.RadarPixels=bytes;
                    EventText("雷达回波  ·  "+At(item.Time),"正在载入较早的观测帧。暗色区域表示站网未覆盖。");
                    Redraw();
                }
                EventHeading.Text="雷达回波  ·  "+At(loaded[0].Instant)+$"    {loaded.Count}/{frames.Length}";
            }catch(Exception ex)when(!ct.IsCancellationRequested && (Feeds.Recoverable(ex)||ex is System.Runtime.InteropServices.COMException)){
                if(loaded.Count==0 && item==frames[0])throw;
            }
        }
        ct.ThrowIfCancellationRequested();
        if(loaded.Count==0)throw new InvalidDataException("无回波图块");
        loaded.Reverse();radarCount=loaded.Count;
        validUntil=Utc+600;
        var minutes=(loaded[^1].Instant-loaded[0].Instant)/60;
        bool gaps=loaded.Count<frames.Length || loaded.Skip(1).Where((row,i)=>row.Instant-loaded[i].Instant!=600).Any();
        eventNote=$"历史 {minutes} 分钟  ·  {loaded.Count} 帧"+(gaps?"，有缺帧":"");
        if(!gaps && RadarCovers(place.lon,place.lat) && Nowcast.Candidate(place.lat,place.lon)){
            try{
                var point=await feeds.ShortAsync(place.lat,place.lon,ct);
                ct.ThrowIfCancellationRequested();
                if(point.JoinsFourHours(frames)){
                    loaded.AddRange(point.Steps.Where(p=>p.Time>frames[^1].Time).Select(p=>new StepData(p.Time,null,p.Rate)));
                    eventNote="4 小时  ·  先看回波，再看选点外推";
                    Link("MET Norway","https://api.met.no/weatherapi/nowcast/2.0/documentation",true);
                    validUntil=Math.Min(validUntil,point.Updated+450);
                }
            }catch(Exception ex)when(!ct.IsCancellationRequested && Feeds.Recoverable(ex)){}
        }
        ct.ThrowIfCancellationRequested();
        SetExtraFrames(loaded.ToArray(),radarCount-1);
    }
    async Task LoadForecastPoint(CancellationToken ct)
    {
        Link("MET Norway","https://api.met.no/weatherapi/nowcast/2.0/documentation");
        if(!Nowcast.Candidate(place.lat,place.lon)){
            EventText("短临外推  ·  暂未覆盖","此来源服务挪威、瑞典、芬兰和丹麦部分地区。这里可切换到雷达回波或逐时降水。");return;
        }
        var point=await feeds.ShortAsync(place.lat,place.lon,ct);
        ct.ThrowIfCancellationRequested();
        if(point.Steps.Length==0){
            EventText("短临外推  ·  该点无资料","站网未覆盖或暂时无法生成短临预报。可点击地图选择其他位置。");return;
        }
        var span=(point.Steps[^1].Time-point.Steps[0].Time)/60;
        validUntil=Math.Max(Utc+150,point.Updated+480);
        eventNote=$"发布 {At(point.Updated)}  ·  {span} 分钟"+(point.Continuous?"":"，有缺帧");
        SetExtraFrames(point.Steps.Select(p=>new StepData(p.Time,null,p.Rate)).ToArray(),0);
    }
    void SetExtraFrames(StepData[] items,int initial){
        observations=items;
        eventChanging=true;
        EventTimeline.Visibility=Visibility.Visible;EventTime.Minimum=0;EventTime.Maximum=Math.Max(1,items.Length-1);
        EventTime.Value=initial;eventChanging=false;
        ShowExtraFrame(initial);
    }
    void ShowExtraFrame(int index){
        if(extra==null || index<0 || index>=observations.Length)return;
        var sample=observations[index];eventPosition=index;
        eventChanging=true;EventTime.Value=index;eventChanging=false;
        extra.RadarPixels=sample.Pixels;extra.IsForecast=sample.Rate.HasValue;
        RadarKey.Visibility=Show(Mode==AtlasMode.Radar && !extra.IsForecast && Scene.ActualHeight>450);
        EventClock.Text=At(sample.Instant);
        AutomationProperties.SetName(EventTime,TitleFor(Mode)+"  "+EventClock.Text+"  "+forecast.Region.Zone);
        if(sample.Rate is {} rate){
            var label=rate.ToString("0.0#")+" mm/h";
            extra.Badge=label;
            EventText("选点短临外推  ·  "+label,eventNote+"  ·  仅显示所选位置的预测降水强度，蓝点为外推值。");
        }else{
            var inside=RadarCovers(place.lon,place.lat);
            extra.Badge=inside?"覆盖区":"无覆盖";
            EventText("雷达回波  ·  "+eventNote,(inside?"选点在站网范围内":"选点暂未覆盖")+
                "，暗色遮罩标出非覆盖区。时间按城市当地显示，实际站点可能延迟或停报。");
        }
        Redraw();
    }
    async Task LoadWarnings(CancellationToken ct){
        var area=forecast.Region;
        var agency=HazardData.Agency(area.City,place.lat,place.lon);
        if(agency==AlertAgency.None){
            EventText("天气预警  ·  暂未覆盖","当前仅接入香港天文台和美国国家气象局部分地区。未覆盖或查询未返回记录时，请查阅当地气象部门的最新公告。");
            if(area.City.Country=="中国")Link("查看中央气象台","https://www.nmc.cn/");
            else Link("世界气象组织  ·  严重天气","https://severeweather.wmo.int/");
            return;
        }
        if(agency==AlertAgency.Hko)
            Link("© 香港特区政府 · 香港天文台 · DATA.GOV.HK","https://data.gov.hk/sc-data/dataset/hk-hko-rss-weather-warning-summary");
        else Link("美国国家气象局  ·  NWS","https://www.weather.gov/alerts");
        var data=await feeds.WarningsAsync(agency,place.lat,place.lon,ct);
        ct.ThrowIfCancellationRequested();
        warnings=data.Value;
        validUntil=data.Fetched.ToUnixTimeSeconds()+135;
        foreach(var w in warnings)if(w.Until is {} until)validUntil=Math.Min(validUntil,until);
        if(warnings.Length==0){
            EventText("天气预警  ·  "+At(data.Fetched.ToUnixTimeSeconds()),"本次查询没有返回有效预警。请以当地气象部门最新公告为准。");
            return;
        }
        Choices(warnings.Select(w=>w.Name).ToArray());
        await ChooseEvent(0);
    }
    void Choices(string[] names){
        eventChanging=true;EventChoice.ItemsSource=names;EventChoice.SelectedIndex=0;
        EventChoice.Visibility=Show(names.Length>1);eventChanging=false;
    }
    async Task LoadStorms(CancellationToken ct){
        Link("© 欧盟 · GDACS","https://www.gdacs.org/");
        Link("使用说明","https://www.gdacs.org/About/termofuse.aspx",true);
        stormArchive=false;
        try{
            var data=await feeds.StormsAsync(ct);
            ct.ThrowIfCancellationRequested();
            storms=data.Value;
            validUntil=data.Fetched.ToUnixTimeSeconds()+1220;
        }catch(Exception e)when(Feeds.Recoverable(e) && !ct.IsCancellationRequested){
            stormArchive=true;
            storms=HazardData.History();
#if VERIFY
            Probe.Write("GDACS latest list unavailable: "+e.Message+"; opening timestamped archive");
#endif
            if(storms.Length==0)throw;
        }
        if(storms.Length==0){
            EventText("台风与热带气旋","GDACS 在近 180 天的查询中未返回事件，请查看当地气象部门公告。");return;
        }
        Choices(storms.Select(s=>(s.Active?"更新中  ":"历史  ")+s.Name).ToArray());
        await ChooseEvent(0);
    }
    async Task ChooseEvent(int index){
        if(!initialized || extra==null || eventStop==null || index<0)return;
        if(Mode==AtlasMode.Warnings && index<warnings.Length){
            var w=warnings[index];
            extra.IsAlert=true; extra.Badge="预警";
            string date=At(w.Issued)+(w.Until.HasValue?" 至 "+At(w.Until.Value):" 更新");
            EventText(w.Name+"  ·  "+warnings.Length+" 条",w.Agency+"  ·  "+date+"  ·  "+w.Area+"  ·  "+w.Detail+"。以发布机构最新公告为准。");
            Redraw();return;
        }
        if(Mode!=AtlasMode.Storms||index>=storms.Length)return;
        var storm=storms[index];
        var ct=eventStop.Token;
        int turn=++trackSerial;
        extra.Storm=storm;extra.Segments=[];extra.StrokeCount=0;
        string title=(storm.Active?"更新中  ·  ":"历史事件  ·  ")+storm.Name;
        string summary=UtcDay(storm.Begin)+" – "+UtcDay(storm.End)+" UTC  ·  "+
            (stormArchive?"实时查询失败，仅显示本地历史记录  ·  ":storms.Any(s=>s.Active)?"":"近 180 天查询无进行中记录  ·  ");
        EventText(title,summary+"正在载入事件路径…");
        EventBusy.IsActive=true;EventReload.IsEnabled=false;Redraw();
        try{
            var data=HazardData.SavedTrack(storm)??(await feeds.TrackAsync(storm,ct)).Value;
            if(ct.IsCancellationRequested || trackSerial!=turn || extra==null)return;
            extra.Segments=data;
            EventText(title,summary+(data.Length==0?"仅有事件位置":"线段为 GDACS 事件路径")+"。圆点标注事件坐标，请以当地官方通报为准。");
        }catch(Exception ex)when(Feeds.Recoverable(ex)){
            if(!ct.IsCancellationRequested && turn==trackSerial)EventText(title,summary+"路径暂不可用，仅显示事件坐标。");
        }finally{
            if(turn==trackSerial && !closed){
                EventBusy.IsActive=false;EventReload.IsEnabled=true;Redraw();
            }
        }
    }
    async Task LoadFlashes(CancellationToken ct){
        Link("芬兰气象研究所  ·  FMI","https://en.ilmatieteenlaitos.fi/open-data");
        if(!HazardData.LightningArea(forecast.Region.City.Latitude,forecast.Region.X)){
            EventText("闪电  ·  暂未覆盖","该观测源仅在欧洲北部部分区域提供探测记录。未覆盖地区不显示推测闪电。");return;
        }
        var data=await feeds.LightningAsync(forecast.Region,ct);
        ct.ThrowIfCancellationRequested();
        var window=data.Value;
        extra!.Flashes=window.Items;
        validUntil=window.End+245;
        var count=window.Items.Length;
        var msg=count==0?"本区域查询未返回探测记录。":"按事件坐标和秒合并，共 "+count+" 处记录。最近一条 "+At(window.Items[^1].Time,"HH:mm:ss")+"。";
        EventText("闪电观测  ·  "+At(window.Start,"HH:mm")+" – "+At(window.End,"HH:mm"),msg+"探测范围和可用性会变化，请以当地官方公告为准。");
        Redraw();
    }
}
