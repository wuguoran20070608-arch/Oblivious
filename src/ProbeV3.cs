#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Input;
using Oblivious.Core;
using Windows.System;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Numerics;
namespace Oblivious;

public sealed partial class MainWindow
{
    private double _holdZoom=-1,_testScale;
    private async Task AcceptV3(string suite,Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        int passed=0;
        void Assert(bool condition,string label)
        {
            Probe.Write((condition?"OK ":"FAIL ")+label);
            if(!condition)throw new InvalidOperationException(label);
            passed++;
        }
        async Task Tap(Button b)
        {
            if(!b.IsEnabled || !b.IsLoaded)throw new InvalidOperationException("Not available "+b.Name);
            var peer=new ButtonAutomationPeer(b);
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
            await Task.Delay(190);
        }
        async Task AwaitPhoto(string key,bool settled=true)
        {
            for(int i=0;i<100 && (_isDecoding || _atmosphere.Blend.Key!=key || settled && _atmosphere.Blend.InFlight);i++)
                await Task.Delay(40);
            Assert(_atmosphere.Blend.Key==key && !_isDecoding && (!settled || !_atmosphere.Blend.InFlight) &&
                DisplayedPhoto is {PixelWidth:>100},key+" decoded "+(settled?"and settled":""));
        }
        static double Left(FrameworkElement e,FrameworkElement relative)=>e.TransformToVisual(relative).TransformPoint(new Point(0,0)).X;
        async Task ScaledShot(double factor)
        {
            // The hero suspends when the forecast has scrolled it out of view. Exercise
            // resolution changes only after navigation and the return animation have settled.
            Scroller.Focus(FocusState.Programmatic);
            Scroller.ChangeView(null,0,null,true);
            await Task.Delay(180);
            CheckViewport();
            Assert(!_outOfView && _atmosphere.Ready, $"visible hero before scaling to {factor:P0}");
            _atmosphere.SurfaceScale=(float)factor;
            _atmosphere.Redraw();
            Assert(_atmosphere.SurfaceSize==((int)Math.Ceiling(Hero.ActualWidth*factor),(int)Math.Ceiling(Hero.ActualHeight*factor)),
                $"Win2D surface at {factor:P0} {_atmosphere.SurfaceSize}");
            Search.Focus(FocusState.Keyboard);
            Search.Text="武汉";
            await SearchAsync("武汉",false);
            Assert(Search.ItemsSource is City[] list && list[0]==WeatherService.Wuhan && DismissSearch(),$"city lookup at {factor:P0}");
            Search.Text="";
            var timeBefore=(_metric,_selectedHour);
            Assert(GoToMorning() && FocusReading.Text.Contains("明天 08:00") && _metric==ForecastMetric.Wind,$"morning wind at {factor:P0}");
            await Task.Delay(445);
            Probe.Write($"focus {FocusManager.GetFocusedElement(Root.XamlRoot)?.GetType().Name} suggestions {Search.IsSuggestionListOpen}");
            Assert(!Search.IsSuggestionListOpen && _hourPool[_selectedHour-_offset].Button.FocusState==FocusState.Keyboard,$"focus in forecast at {factor:P0}");
            var bitmap=new RenderTargetBitmap();
            double dpi=Root.XamlRoot.RasterizationScale;
            int width=(int)Math.Round(Root.ActualWidth*factor/dpi),height=(int)Math.Round(Root.ActualHeight*factor/dpi);
            await bitmap.RenderAsync(Root,width,height);
            var bytes=(await bitmap.GetPixelsAsync()).ToArray();
            using var output=File.Create(Path.Combine(Probe.Dir,$"scale{(int)(factor*100)}.png"));
            using var stream=output.AsRandomAccessStream();
            var encoder=await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId,stream);
            encoder.SetPixelData(BitmapPixelFormat.Bgra8,BitmapAlphaMode.Premultiplied,(uint)bitmap.PixelWidth,(uint)bitmap.PixelHeight,96,96,bytes);
            await encoder.FlushAsync();
            Assert(Math.Abs(bitmap.PixelWidth-Root.ActualWidth*factor)<3 && Math.Abs(bitmap.PixelHeight-Root.ActualHeight*factor)<3,$"target {factor:P0} {bitmap.PixelWidth}x{bitmap.PixelHeight} desktop {Root.XamlRoot.RasterizationScale}");
            Assert(EscapeView() && timeBefore==(_metric,_selectedHour),$"return to forecast at {factor:P0}");
            DismissSearch();
            _atmosphere.SurfaceScale=null;
            _atmosphere.Redraw();
        }
        if(suite is "attire" or "all")
        {
            SetPreview("day");
            _samplePlace=PlaceIndex.All.Single(p=>p.Code=="420111").City;
            AnimateScene();HeatSlider.Value=30;SpeedSlider.Value=38;
            await AwaitPhoto("day");await Task.Delay(3200);
            string hat=Summary.Text;
            var rig=_atmosphere.Motion;
            Assert(hat.Contains("遮阳帽") && rig.HatSeat==1,"hat seated before gust");
            int changes=rig.PropChanges;
            for(int i=0;i<6;i++)
            {
                int speed=i%2==0?39:38;
                SpeedSlider.Value=speed;
                await Task.Delay(170);
                Assert(Summary.Text==hat && WindReading.Text.Contains(speed.ToString()) &&
                    rig.PropChanges==changes,"brim stable with current "+speed+" reading");
            }
            SpeedSlider.Value=39;
            await Task.Delay(3000);
            Assert(Summary.Text!=hat && rig.Prop==HandProp.None && rig.PropChanges==changes+1,
                "sustained gust stows hat exactly once");
            SetPreview("rain");SpeedSlider.Value=29;
            await AwaitPhoto("rain");await Task.Delay(2350);
            string wet=Summary.Text;
            Assert(rig.Canopy==1 && wet.Contains("雨伞"),"umbrella open");
            changes=rig.PropChanges;
            for(int i=0;i<6;i++)
            {
                int speed=i%2==0?30:29;
                SpeedSlider.Value=speed;
                await Task.Delay(170);
                Assert(rig.Canopy==1 && Summary.Text==wet && WindReading.Text.Contains(speed.ToString()) &&
                    rig.PropChanges==changes,"canopy stable with current "+speed+" reading");
            }
            SpeedSlider.Value=30;
            await Task.Delay(2250);
            Assert(rig.PropChanges==changes+1 && rig.Canopy==0 && rig.Wearing.Hood && Summary.Text.Contains("带帽"),
                "umbrella stows once before hood");
            _vm.Prefs.ShowPerson=false;AnimateScene();
            Assert(_atmosphere.PresentedOutfit==null && TravelerTarget.Visibility==Visibility.Collapsed,"hidden character");
            SetPreview("snow");await AwaitPhoto("snow");await shot("snow-hidden",Hero);
            _vm.Prefs.ShowPerson=true;AnimateScene();
            Assert(rig.Wearing==_attire && rig.BrushCount==0 && _atmosphere.PresentedOutfit==rig.Wearing,"resume snow outfit");
            SetPreview(null);await Task.Delay(600);
        }
        if(suite is "transitions" or "all")
        {
            SetPreview("day");await AwaitPhoto("day");
            await Task.Delay(2000);
            var plate=DisplayedPhoto;
            _slowDecode=800;
            SetPreview("rain");
            await Task.Delay(255);
            Assert(_isDecoding && _conditions.Rain && _committed.Key=="day" && _atmosphere.Blend.Key=="day" &&
                DisplayedPhoto==plate && SkyStatus.Visibility==Visibility.Visible,"slow decode preserves all previous visuals");
            SetPreview("storm"); await Task.Delay(93);SetPreview("snow"); SpeedSlider.Value=22;
            await AwaitPhoto("snow");
            Assert(_committed.Snow && _committed.Speed==22 && _photos.Count(x=>x.ImageSource!=null)==1,
                "obsolete rain and storm discarded, latest dial value retained");
            _forceFailure="fog";_slowDecode=0;
            SetPreview("fog");
            await Task.Delay(220);
            Assert(_committed.Key=="snow" && _atmosphere.Blend.Key=="snow" && SkyStatus.Visibility==Visibility.Visible && !_isDecoding,"failed decode retains complete scene");
            _forceFailure=null; SetPreview("fog");await AwaitPhoto("fog");
            Assert(SkyStatus.Visibility==Visibility.Collapsed,"same failed key can be retried");
            SetPreview("day");await AwaitPhoto("day");
            _atmosphere.HoldFraction=.5;
            SetPreview("rain");await AwaitPhoto("rain",false);
            await Task.Delay(140);
            var blend=_atmosphere.Blend;
            Assert(blend.InFlight && Math.Abs(blend.Weight(blend.Target)-.5f)<.011f && _plates.Count(p=>p.Opacity>0)==2,"50 percent shared timeline");
            await shot("half-rain",Hero);
            SetPreview("night");await AwaitPhoto("night",false);
            Assert(blend.Weight(SceneBlend.Index("day"))>.49f && blend.Weight(SceneBlend.Index("rain"))>.49f,"interrupted cross-fade continues without black");
            _atmosphere.HoldFraction=-1;
            await AwaitPhoto("night");
            Assert(_plates.Count(x=>x.Opacity>0)==1 && _photos.Count(x=>x.ImageSource!=null)==1,"finished transition pruned");
            _atmosphere.HoldFraction=.36;
            SetPreview("day");await AwaitPhoto("day",false);
            _vm.Prefs.Quality=MotionQuality.Still;
            AnimateScene();
            Assert(!_atmosphere.Blend.InFlight && !_atmosphere.Running && _atmosphere.Motion.Grip==0,"disable animation during weather change");
            _atmosphere.HoldFraction=-1;
            ToggleExpansion();Assert(!_zooming && _expanded,"instant expand in still mode");ToggleExpansion();
            _vm.Prefs.Quality=MotionQuality.Standard;AnimateScene();
            await Task.Delay(320);
            double collapsed=Hero.ActualHeight;
            Scroller.ChangeView(null,19,null,true);await Task.Delay(175);
            double origin=Scroller.VerticalOffset;
            _holdZoom=.4;
            ToggleExpansion();await Task.Delay(220);
            Assert(_zooming && _exposed>collapsed+10 && _exposed<Hero.ActualHeight-10,$"partial reveal, exposed {_exposed:F2}/{Hero.ActualHeight}");
            await shot("half-expanded",null);
            var previous=_exposed;
            _holdZoom=0;
            ToggleExpansion();
            await Task.Delay(135);
            Assert(_zooming && Math.Abs(previous-_exposed)<1,"reverse from current progress");
            _holdZoom=-1;
            await Task.Delay(500);
            Assert(!_zooming && !_expanded && Math.Abs(Hero.ActualHeight-collapsed)<1 &&
                Math.Abs(Scroller.VerticalOffset-origin)<2,"collapse restores original viewport");
            Scroller.ChangeView(null,0,null,true);
            for(int j=0;j<8;j++)
            {
                ToggleExpansion();
                await Task.Delay(40+8*j);
            }
            await Task.Delay(640);
            Assert(!_zooming&&!_expanded && Forecast.Translation==Vector3.Zero && Math.Abs(Hero.ActualHeight-collapsed)<1,"rapid expand/collapse stable");
            ToggleExpansion();await Task.Delay(85);
            Probe.DisableAnimation=true;MotionChanged(_ui,new object());
            await Task.Delay(220);
            Assert(!_zooming&&_expanded&&!_atmosphere.Running,"reduced motion settles interrupted expansion");
            Probe.DisableAnimation=false;MotionChanged(_ui,new object());
            await Task.Delay(240);ToggleExpansion();await Task.Delay(520);
            SetPreview(null);
            await Task.Delay(670);
        }
        if(suite is "keyboard" or "all")
        {
            var stable=new[]{Tabs.Children[0],Tabs.Children[1],Tabs.Children[2],TimeCells.Children[3],Week.Children[2]};
            await Tap(_hourPool[3].Button);
            Assert(SelectedColumn==3 && FocusReading.Text.Contains(_timeline.Samples[_offset+3].Time.ToString("HH:mm")),"select hour by UI Automation");
            var item=_hourPool[3].Button;
            bool focused=item.Focus(FocusState.Keyboard);
            await Task.Delay(90);
            Assert(focused && item.FocusState==FocusState.Keyboard,"keyboard focus inside hour grid");
            Assert(HandleHourKey(VirtualKey.Right,_selectedHour) && SelectedColumn==4 && _hourPool[4].Button.FocusState==FocusState.Keyboard,"keyboard step and focus");
            await Tap((Button)Tabs.Children[2]);
            await shot("wind",HourlyCard);
            Assert(_metric==ForecastMetric.Wind && SelectedColumn==4 && FocusReading.Text.Contains("风速") && ((Button)Tabs.Children[2]).IsTabStop && PlotTitle.Text=="风速","wind keeps selection and updates active metric");
            for(int j=0;j<10;j++){SelectMetric(j%3);await Task.Delay(31);}
            SelectMetric(1);await Task.Delay(310);
            Assert(_metric==ForecastMetric.Precipitation && ((Button)Tabs.Children[1]).IsTabStop && ((RadioMenuFlyoutItem)MetricMenu.Items[1]).IsChecked,"retarget tab in flight");
            Assert(ReferenceEquals(stable[0],Tabs.Children[0]) && ReferenceEquals(stable[1],Tabs.Children[1]) && ReferenceEquals(stable[2],Tabs.Children[2]) &&
                ReferenceEquals(stable[3],TimeCells.Children[3]) && ReferenceEquals(stable[4],Week.Children[2]),"native button identity stable");
            HandleHourKey(VirtualKey.End,4);
            Assert(_selectedHour==HourCount-1 && !Next.IsEnabled && _hourPool[Slots-1].Button.FocusState==FocusState.Keyboard,"end reaches last hour across pages");
            HandleHourKey(VirtualKey.Home,HourCount-1);
            HandleHourKey(VirtualKey.PageDown,0);
            HandleHourKey(VirtualKey.Enter,_selectedHour);
            Assert(_selectedHour==_timeline.Dates[1].Range.First && _offset==_selectedHour && _hourPool[0].Button.IsTabStop,"home, page and enter");
            HandleHourKey(VirtualKey.Left,_selectedHour);
            Assert(_offset==0 && _selectedHour==Slots-1 && _hourPool.Take(Slots).Count(x=>x.Button.IsTabStop)==1,"left wraps back one page with single tab stop");
            resize(500,700);await Task.Delay(460);
            Assert(_offset<=_selectedHour && _selectedHour<_offset+Slots && _hourPool[_selectedHour-_offset].Button.IsTabStop,"selected hour survives resize");
            await shot("compact-chart",HourlyCard);
            Search.Focus(FocusState.Keyboard);Search.Text="";await SearchAsync("",false);
            Assert(Search.ItemsSource is City[] {Length:>0},"empty search repopulates favorites and suggestions");
            Search.Focus(FocusState.Keyboard);
            Search.IsSuggestionListOpen=true;
            Assert(EscapeView() && !Search.IsSuggestionListOpen,"Escape closes suggestions before other actions");
            Search.Text="武汉";
            var pendingSearch=SearchAsync(Search.Text,false);
            Assert(EscapeView(),"Escape cancels debounced search");
            await pendingSearch;await Task.Delay(380);
            Assert(!Search.IsSuggestionListOpen && _searchRequest==null,"cancelled suggestions stay closed");
            Search.Text="";
            resize(1180,758);await Task.Delay(520);
            StartDemo(true);await Task.Delay(180);
            Assert(_preview=="day" && SkyPicker.FocusState==FocusState.Keyboard,"demo focuses weather picker");
            Assert(EscapeView() && _preview==null && DemoStart.FocusState==FocusState.Keyboard,"Esc restores demo entry");
            await Task.Delay(610);
            _hourPool[_selectedHour-_offset].Button.Focus(FocusState.Keyboard);
            var before=(_selectedHour,_metric);
            Assert(GoToMorning(),"jump to tomorrow local time");await Task.Delay(630);
            Assert(_metric==ForecastMetric.Wind && _timeline.Samples[_selectedHour].Time==_vm.Report!.Time.Date.AddDays(1).AddHours(8) &&
                FocusReading.Text.Contains("明天 08:00") && _hourPool[_selectedHour-_offset].Button.FocusState==FocusState.Keyboard,
                "morning wind, date and keyboard focus");
            await shot("morning",HourlyCard);
            Assert(EscapeView() && before==(_selectedHour,_metric) && _hourPool[_selectedHour-_offset].Button.FocusState==FocusState.Keyboard,
                "return to selected metric, hour and focus");
            SelectMetric(0);ToCurrent();
        }
        if(suite is "scale" or "all")
        {
            foreach(double factor in new[]{1.25,1.5,2})await ScaledShot(factor);
            Scroller.Focus(FocusState.Programmatic);Scroller.ChangeView(null,0,null,true);
            var live=_vm.Report!;
            var simulated=live with{City=live.City with {Name="大兴安岭地区呼中气象观测站"},Temperature=-32.7,
                FeelsLike=-47.1,Code=75,WindSpeed=110.4,WindDirection=270};
            _vm.Prefs.Fahrenheit=true;Apply(simulated);
            foreach(double scale in new[]{1,1.25,1.5,2})
            {
                _testScale=scale;
                foreach(int width in new[]{500,659,660,779,780,839,840,959,960,1050,1180})
                {
                    resize(width,800);Layout();await Task.Delay(150);
                    Assert(Left(Star,Hero)+Star.ActualWidth<=Left(SceneTools,Hero)-2 && Left(SceneTools,Hero)+SceneTools.ActualWidth<=Hero.ActualWidth+1 &&
                        OutfitButton.Visibility==Visibility.Visible && Left(TravelerTarget,Hero)>Left(Readings,Hero)+Readings.ActualWidth-2 &&
                        TimeCells.Children.Count==Slots,$"geometry width={width} layout text multiplier={scale}");
                    if(width==500 && scale is 1 or 2)
                    {
                        Scroller.ChangeView(null,0,null,true);
                        await shot($"scale-slim{scale}",null);
                    }
                }
            }
            _testScale=0;_vm.Prefs.Fahrenheit=false;Layout();Apply(live);
            Contrast=true;Repaint();WeatherText();await shot("contrast-path",null);
            Assert(_hourPool[_selectedHour-_offset].Panel.BorderThickness.Left==2,"contrast selection shape");
            Contrast=HighContrastActive();Repaint();WeatherText();
        }
        Assert(_atmosphere.DrawErrors==0 && _atmosphere.Ready && _atmosphere.Error==null && passed>0,"healthy renderer");
        Probe.Write($"PASS {passed} v3 assertions {suite}");
    }
}
#endif
