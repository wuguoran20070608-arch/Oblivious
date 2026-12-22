#if VERIFY
using Microsoft.UI.Xaml;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

public sealed partial class MainWindow
{
    private async Task ExercisePlaces(string suite,Func<string,FrameworkElement?,Task> capture,Action<int,int> resize)
    {
        StackPanel PlaceHome() => (StackPanel)((ScrollViewer)_placeHost!.Children[0]).Content;
        ListView Choices() => ((Grid)_placeHost!.Children[0]).Children.OfType<ListView>().Single();
        _vm.Prefs.AutoRefresh=false;
        int count=0;
        void Expect(bool ok,string label)
        {
            if(!ok) throw new InvalidOperationException(label);
            Probe.Write("OK "+label);
            count++;
        }
        async Task Reached(string? code,string key)
        {
            for(int j=0;j<150 && (_isDecoding || _atmosphere.Blend.InFlight || _committed.Landscape?.Code!=code ||
                _committed.Key!=key || _zooming);j++) await Task.Delay(32);
            Expect(!_isDecoding && !_atmosphere.Blend.InFlight && _committed.Landscape?.Code==code &&
                _committed.Key==key && DisplayedPhoto is {PixelWidth:>640} && _atmosphere.DrawErrors==0 &&
                _photos.Count(p=>p.ImageSource!=null)==1, $"render {code} {key} actual={_committed.Landscape?.Code} {_committed.Key} {SkyStatusLabel.Text} decode={_isDecoding} inflight={_atmosphere.Blend.InFlight} zoom={_zooming} loaded={_photos.Count(p=>p.ImageSource!=null)} errors={_atmosphere.DrawErrors} {_atmosphere.Error}");
        }
        var source=_vm.Report!;
        var samples=new[]{"420111","420106","420116"}.Select(k=>PlaceIndex.All.Single(e=>e.Code==k)).ToArray();
        if(suite=="cities")
        {
            var codes = new[]{"420111","110105","310115","440105","440304","330106",
                "510104","500103","320102","610113","430104","120106"};
            var choices = codes.Select(k=>PlaceIndex.All.Single(e=>e.Code==k)).ToArray();
            Expect(Popular.Select(p=>p.Name).SequenceEqual(choices.Select(e=>e.Parent)),"one district per popular city");
            foreach(var e in choices)
            {
                var query=e.City.Name;
                Search.Focus(FocusState.Keyboard);
                Search.Text=query;
                await SearchAsync(query,true);
                for (int i=0;i<180 && _loading;i++) await Task.Delay(85);
                Expect(!_loading && _vm.Report is {IsCached:false,Hours.Length:>=24,Days.Length:7} fresh &&
                    fresh.City==e.City && fresh.TimeZone=="Asia/Shanghai" && _vm.Prefs.Current==e.City &&
                    Place.Text==e.City.Name,"live district report "+e.Code+" "+e.City.Name);
                await Reached(e.Code,SceneWeather.Live(_vm.Report!).Key);
                Expect(Landmark.Text==e.Landmark,"actual city landmark "+e.Landmark);
                await capture("live-"+e.Code,Root);
            }
            Probe.Write($"PASS cities {choices.Length} live districts, {count} checks, {_atmosphere.DrawErrors} errors");
            return;
        }
        if(suite=="names")
        {
            var longest = PlaceIndex.All.Single(p=>p.Code=="500241");
            await LoadCityAsync(longest.City);
            Expect(_vm.Report?.City.Id==longest.City.Id,"live autonomous county forecast");
            await Reached(longest.Code,SceneWeather.Live(_vm.Report!).Key);
            _vm.Prefs.Stars.AddRange(new[]{"500241","420106","420111","310115","440303","120106","500242"}
                .Select(code=>PlaceIndex.All.First(p=>p.Code==code).City));
            SaveSettings(); DrawStar();
            var saved = new WeatherViewModel(Probe.Dir);
            Expect(saved.Prefs.Stars.Count==7 && saved.Favorite,"long names with district stars");
            foreach(int width in new[]{1180,960,898,820,675,640,595,550,500})
            {
                resize(width,780);
                await Task.Delay(265);
                Expect(Place.Text==(width<900 ? "秀山县" : longest.City.Name) &&
                    AutomationProperties.GetName(Place)==longest.City.Name,"full accessible city and compact title "+width);
                Expect(!Place.IsTextTrimmed,"district name fits "+width);
                var left=BottomLine.TransformToVisual(Hero).TransformPoint(default).X+BottomLine.ActualWidth;
                var right=PlaceCaption.TransformToVisual(Hero).TransformPoint(default).X;
                Expect(PlaceCaption.Visibility==Visibility.Visible && right-left>=6,"bottom clearance "+width+" "+(right-left));
                if(width is 1180 or 500)await capture("long-"+width,Root);
            }
            BuildPlaces();
            var content=_places.Content;
            _places.Content=new StackPanel();
            var frame=new Border { Background=Ink(0xFAFBFD),CornerRadius=new CornerRadius(10),Padding=new Thickness(14),
                BorderBrush=Divider,BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Right,
                VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,24,0),Child=content };
            Body.Children.Add(frame);
            await capture("favorites",frame);
            var allStars=PlaceHome().Children.OfType<Button>()
                .Single(b=>AutomationProperties.GetName(b)=="查看全部收藏");
            ((IInvokeProvider)new ButtonAutomationPeer(allStars).GetPattern(PatternInterface.Invoke)).Invoke();
            await Task.Delay(240);
            var list=Choices();
            Expect(list.Items.Count==7 && list.Items[0] is PlaceChoice,"long names use saved list template");
            for(int n=0;n<list.Items.Count;n++)
            {
                list.ScrollIntoView(list.Items[n]);
                await Task.Delay(100);
                var item=(ListViewItem)list.ContainerFromIndex(n);
                var root=(Grid)item.ContentTemplateRoot;
                var labels=((StackPanel)root.Children[0]).Children.OfType<TextBlock>().ToArray();
                Expect(labels.Length==2 && labels.All(t=>!t.IsTextTrimmed) && labels[0].Text==((PlaceChoice)list.Items[n]).Title,
                    "unclipped "+AutomationProperties.GetName(item));
            }
            await capture("all-favorites",frame);
            frame.Child=null; Body.Children.Remove(frame);
            Probe.Write($"PASS names {count} checks, {_atmosphere.DrawErrors} drawing errors");
            return;
        }
        if (suite == "locate")
        {
            await AuditLocation(capture, Reached);
            return;
        }
        if(suite=="matrix" || suite=="lighting")
        {
            _vm.Prefs.Quality=MotionQuality.Still;
            SetPreview("day");
            if(!_expanded)ToggleExpansion();
            using var process=System.Diagnostics.Process.GetCurrentProcess();
            long peak=0;
            int n=0;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            foreach(var e in PlaceIndex.All)
            {
                if(suite=="lighting" && e.Code is not ("420100" or "420111" or "310115" or "440304" or
                    "110105" or "510104" or "330106" or "420106" or "120106" or "510108" or "500103"))continue;
                if(suite=="lighting" && !File.Exists(e.ImageFile))continue;
                _samplePlace=e.City;
                var colors=new HashSet<int>();
                foreach(var (key,_) in Scenes)
                {
                    if(suite=="lighting" && key is not ("night" or "dusk" or "day" or "snow"))continue;
                    SetPreview(key);
                    await Reached(e.Code,key);
                    var photo=(WriteableBitmap)DisplayedPhoto!;
                    using var stream=photo.PixelBuffer.AsStream();
                    var hash=new HashCode();
                    var rgb=new byte[4];
                    for(int y=1;y<10;y++)for(int x=1;x<16;x++)
                    {
                        stream.Position=((photo.PixelHeight*y/10)*photo.PixelWidth+photo.PixelWidth*x/16)*4L;
                        stream.ReadExactly(rgb);
                        hash.Add(BitConverter.ToInt32(rgb));
                    }
                    Expect(colors.Add(hash.ToHashCode()),"distinct lighting "+e.Code+" "+key);
                    if(suite=="lighting")await capture(e.Code+"-"+key,Hero);
                }
                process.Refresh();
                peak=Math.Max(peak,process.PrivateMemorySize64);
                n++;
                if(n%10==0)Probe.Write($"rendered {n}, {timer.Elapsed.TotalSeconds:F1}s, private {process.PrivateMemorySize64/1048576} MiB");
            }
            Probe.Write($"PASS {suite} {n} landscapes, {count} checks, {_atmosphere.DrawErrors} errors, {timer.Elapsed.TotalSeconds:F1}s, peak sampled private {peak/1048576} MiB");
            return;
        }
        if(suite=="gallery")
        {
            _vm.Prefs.Quality=MotionQuality.Still;
            SetPreview("day");
            if(!_expanded)ToggleExpansion();
            int n=0;
            var names=new HashSet<string>();
            foreach(var e in PlaceIndex.All)
            {
                _samplePlace=e.City; AnimateScene();
                await Reached(e.Code,"day");
                Expect(names.Add(e.Code) && Landmark.Text.Contains(e.Landmark),"caption "+e.Code);
                if(e.WholeCity || n%20==0)await capture("city-"+e.Code,Hero);
                n++;
            }
            Probe.Write("PASS gallery "+n);
            return;
        }
        var panel=new Border { Background=Ink(0xFAFBFD),CornerRadius=new CornerRadius(10),Padding=new Thickness(14),
            BorderBrush=Divider,BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Right,
            VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,24,0) };
        BuildPlaces();
        var places=_places.Content;
        _places.Content=new StackPanel();
        panel.Child=places;
        Body.Children.Add(panel);
        await capture("choose-city",panel);
        var host=PlaceHome();
        var wuhanButton=host.Children.OfType<Grid>().Single().Children.OfType<Button>()
            .Single(b=>AutomationProperties.GetName(b).StartsWith("武汉"));
        ((IInvokeProvider)new ButtonAutomationPeer(wuhanButton).GetPattern(PatternInterface.Invoke)).Invoke();
        await Task.Delay(250);
        Expect(Choices().Items.Count==14 && ((Grid)_placeHost!.Children[0]).Children.OfType<Button>().Count()==1,"Wuhan picker all 13 + whole city + back");
        await capture("choose-area",panel);
        panel.Child=null;
        Body.Children.Remove(panel);
        Search.Focus(FocusState.Keyboard);
        Search.Text="光谷";
        await SearchAsync("光谷",true);
        Expect(Search.ItemsSource is City[] { Length:>=2 } && _vm.Report==source,"ambiguous query never auto-submitted");
        Search.IsSuggestionListOpen=false; Search.Text="";
        await LoadCityAsync(samples[0].City);
        Expect(_vm.Report?.City.Id==samples[0].City.Id && Place.Text.Contains("洪山区"),"Hongshan network and header");
        var live=_vm.Report!;
        await Reached("420111",SceneWeather.Live(live).Key);
        _vm.ToggleStar();DrawStar();SaveSettings();
        var restored=new WeatherViewModel(Probe.Dir);
        Expect(restored.Prefs.Current.Id==live.City.Id && restored.Favorite,"district persistence");
        await capture("hongshan-live",Root);
        SetPreview("day");
        if(!_expanded)ToggleExpansion();
        foreach(var e in samples)
        {
            _samplePlace=e.City;
            SetPreview("day");
            await Reached(e.Code,"day");
            await capture(e.Code+"-day",Hero);
            foreach(var (key,_) in Scenes.Skip(1))
            {
                SetPreview(key);
                await Reached(e.Code,key);
                if(suite=="pilot" || key is "night" or "rain" or "dusk") await capture(e.Code+"-"+key,Hero);
            }
        }
        Expect(_vm.Report==live && _vm.Prefs.Current.Id==live.City.Id && _vm.Favorite,"demo does not replace live location");
        SetPreview("day");
        await Reached(samples[2].Code,"day");
        _slowDecode=220;
        foreach(var e in new[]{samples[0],samples[2],samples[1]}){_samplePlace=e.City;AnimateScene();await Task.Delay(25);}
        _slowDecode=0;
        await Reached("420106","day");
        _vm.Prefs.Quality=MotionQuality.Still;
        AnimateScene();
        Expect(!_atmosphere.Running,"still mode");
        resize(500,810);
        await capture("compact-area",Root);
        resize(1180,824);
        if(_expanded)ToggleExpansion();
        await capture("tower-collapsed",Hero);
        _brokenPlace="420116";
        _samplePlace=samples[2].City;
        AnimateScene();
        await Reached(File.Exists(PlaceIndex.CityEntry("武汉")!.ImageFile) ? "420100" : null,"day");
        _brokenPlace="420100";
        _samplePlace=WeatherService.Wuhan;
        SetPreview("cloud");
        await Reached(null,"cloud");
        _brokenPlace=null;
        SetPreview(null);
        await Reached("420111",SceneWeather.Live(live).Key);
        var service=_vm.Data;
        _vm.Data=new WeatherService(Path.Combine(Probe.Dir,"Cache"),new System.Net.Http.HttpClient(new OfflineLink()));
        await LoadCityAsync(samples[1].City);
        Expect(_vm.Report?.City.Id==live.City.Id && _committed.Landscape?.Code=="420111","failed switch preserves paired scene and forecast");
        await LoadCityAsync(live.City);
        Expect(_vm.Report is { IsCached:true } && _vm.Report.City.Id==live.City.Id,"offline district cache");
        _vm.Data=service;
        _vm.Prefs.Quality=MotionQuality.Standard;
        foreach(var e in samples.Skip(1))
        {
            await LoadCityAsync(e.City);
            Expect(_vm.Report?.City.Id==e.City.Id && !_vm.Favorite,"actual forecast "+e.Code);
            await Reached(e.Code,SceneWeather.Live(_vm.Report!).Key);
            await capture(e.Code+"-live",Root);
        }
        Probe.Write($"PASS {suite} {count} checks, {_atmosphere.Frames} frames, {_atmosphere.DrawErrors} errors");
    }
}
#endif
