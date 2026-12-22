#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;

namespace Oblivious;

public sealed partial class MainWindow
{
    // Mount native content in the same XAML tree to measure it, without opening any external popup.
    private async Task ExamineControls(Func<string,FrameworkElement?,Task> capture,Action<int,int> resize)
    {
        int n=0;
        void Expect(bool ok,string label)
        {
            Probe.Write((ok?"OK ":"FAIL ")+label);
            if(!ok) throw new InvalidOperationException(label);
            n++;
        }
        var panel=new Border
        {
            Background=Ink(0xFAFBFD),CornerRadius=new CornerRadius(10),Padding=new Thickness(14),
            BorderBrush=Divider,BorderThickness=new Thickness(1),
            HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,
            Margin=new Thickness(0,0,24,0)
        };
        BuildOptions();
        var container=(ScrollViewer)_options.Content;
        _options.Content=new StackPanel();
        panel.Child=container;
        Body.Children.Add(panel);
        var options=(StackPanel)container.Content;
        Control Find(string name) => options.Children.OfType<Grid>().SelectMany(g=>g.Children.OfType<Control>()).Single(c=>AutomationProperties.GetName(c)==name);
        var theme=(ComboBox)Find("外观");
        var unit=(ComboBox)Find("温度单位");
        var motion=(ComboBox)Find("天气动效");
        var person=(ToggleSwitch)Find("显示旅行者");
        var auto=(ToggleSwitch)Find("每 15 分钟刷新");
        var audio=(ToggleSwitch)Find("环境音");
        await capture("preferences",panel);
        Expect(options.ActualWidth>200 && container.ScrollableHeight<1,"settings measured");
        auto.IsOn=false;
        unit.SelectedIndex=1;
        theme.SelectedIndex=2;
        motion.SelectedIndex=1;
        person.IsOn=false;
        panel.Background=Ink(0x242C35);
        Root.Background=Ink(0x19222B);
        await capture("alternate",panel);
        var saved=new WeatherViewModel(Probe.Dir).Prefs;
        Expect(saved is {ShowPerson:false,Theme:ElementTheme.Dark,AutoRefresh:false,Fahrenheit:true,
            Quality:MotionQuality.Light,Ambient:false} && !audio.IsOn && Quality==MotionQuality.Light && Dark && Feels.Text.Contains('F'),"preferences round trip");
        motion.SelectedIndex=2;
        Expect(!_atmosphere.Running,"settings stop timer");
        motion.SelectedIndex=0;
        unit.SelectedIndex=0;
        person.IsOn=true;
        theme.SelectedIndex=1;
        Root.Background=Ink(0xEDF2F8);panel.Background=Ink(0xFAFBFD);
        BuildPlaces();
        var places=_places.Content;
        _places.Content=new StackPanel();
        panel.Child=places;
        await capture("cities",panel);
        var localWeather=_vm.Report!;
        BuildOutfit();
        var content=_wardrobe.Content;_wardrobe.Content=new StackPanel();
        panel.Child=content;
        await capture("why",panel);
        panel.Child=DayPanel(localWeather.Days[1]);
        await capture("dayInfo",panel);
        panel.Child=null;
        Body.Children.Remove(panel);

        SetPreview("day");
        var caches=Directory.GetFiles(Path.Combine(Probe.Dir,"Cache")).Length;
        await LoadCityAsync(localWeather.City);
        Expect(_preview=="day" && _vm.Report is {IsCached:false} && Place.Text=="场景演示","refresh keeps demo visibly separate");
        await LoadCityAsync(Popular[2]);
        Expect(_preview==null && Place.Text=="上海" && _vm.Report?.City==Popular[2],"changing city closes demo");
        var pending=LoadCityAsync(localWeather.City);
        var later=LoadCityAsync(Popular[2]);
        await Task.WhenAll(pending,later);
        Expect(_vm.Report?.City==Popular[2] && _vm.Target==Popular[2],"latest request wins");
        await LoadCityAsync(localWeather.City);
        Expect(Directory.GetFiles(Path.Combine(Probe.Dir,"Cache")).Length==caches+1,"separate validated caches");
        resize(1180,946);
        await capture("overview",null);
        resize(1180,758);
        SetPreview("day");ToggleExpansion();
        HeatSlider.Value=30; SpeedSlider.Value=32;DirectionSlider.Value=90;
        await Task.Delay(2650);
        await capture("scenery",null);
        var layout=Stage.Layout((float)Hero.ActualWidth,(float)Hero.ActualHeight,_conditions,_atmosphere.ClearWidth,_atmosphere.HeaderHeight);
        Expect(Math.Abs(Canvas.GetLeft(TravelerTarget)+TravelerTarget.Width*.5-layout.FootX)<.01,"expanded target aligned");
        SetPreview("rain");
        SpeedSlider.Value=9;
        await Task.Delay(3310);
        await capture("rain_detail",Hero);
        SetPreview(null);
        ToggleExpansion();
        resize(500,722);
        await Task.Delay(450);
        var first=localWeather.Days[0] with {High=-12.3,Low=-28};
        var missing=localWeather with
        {
            City=localWeather.City with {Name="新巴尔虎左旗气象观测点"},
            WindSpeed=double.NaN, WindDirection=-1, FeelsLike=double.NaN, Uv=double.NaN, Precipitation=double.NaN,
            VisibilityKm=double.NaN, Temperature=-18,Code=75, Days=[first,..localWeather.Days.Skip(1)],
            Timeline=null, Hours=[localWeather.Hours[0] with{ WindSpeed=double.NaN },..localWeather.Hours.Skip(1)]
        };
        _metric=ForecastMetric.Wind;
        Apply(missing);
        await Task.Delay(580);
        await capture("missing",null);
        Expect(_attire.Layer==Clothing.Parka && !WindReading.Text.Contains("0") && !Feels.Text.Contains("NaN"),"missing weather data in compact view");
        foreach(var width in new int[]{495,500,622,659,660,719,722,779,780,781,799,800,842,959,960,968,1049,1050,1180,1390})
        {
            resize(width,731);
            await Task.Delay(230);
            var point=Star.TransformToVisual(Hero).TransformPoint(new Windows.Foundation.Point(Star.ActualWidth,0));
            var left=TimePill.TransformToVisual(Hero).TransformPoint(new Windows.Foundation.Point(0,0));
            var right=SceneTools.TransformToVisual(Hero).TransformPoint(new Windows.Foundation.Point(0,0));
            var foot=Stage.Layout((float)Hero.ActualWidth,(float)Hero.ActualHeight,_conditions,_atmosphere.ClearWidth,_atmosphere.HeaderHeight);
            Probe.Write($"width {Root.ActualWidth} hero {Hero.ActualWidth} starEnd {point.X} update {left.X}, traveler {foot.FootX} tools {right.X}");
            bool top=Grid.GetRow(SceneTools)==0;
            var edge=TimePill.TransformToVisual(Hero).TransformPoint(new Windows.Foundation.Point(TimePill.ActualWidth,0));
            Expect(point.X<=left.X-2 && (top?edge.X<right.X:right.X>foot.FootX+.17*foot.PersonHeight),"controls clear "+width);
            ToggleExpansion();
            await Task.Delay(140);
            foot=Stage.Layout((float)Hero.ActualWidth,(float)Hero.ActualHeight,_conditions,_atmosphere.ClearWidth,_atmosphere.HeaderHeight);
            Expect(top || right.X>foot.FootX+.17*foot.PersonHeight,"expanded controls clear "+width);
            ToggleExpansion();
            if(width==660 || width==780)await capture("toolbar"+width,Hero);
        }
        Apply(localWeather);
        Expect(_atmosphere.Ready && _atmosphere.DrawErrors==0,"graphics after rapid resize");
        Probe.Write($"PASS {n} control assertions");
    }
}
#endif
