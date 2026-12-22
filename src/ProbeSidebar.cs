#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Windows.Foundation;
namespace Oblivious;
public sealed partial class MainWindow
{
    partial void TraceNavigation(string action) => TraceSurface(action, NavSurface);

    private void TraceSurface(string action, FrameworkElement? target)
    {
        if (_closed) return;
        var focus = Root.XamlRoot == null ? null : Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(Root.XamlRoot) as FrameworkElement;
        File.AppendAllText(Path.Combine(Probe.Dir,"surfaces.log"),
            FormattableString.Invariant($"{StartClock.ElapsedMilliseconds} {action} nav={_navOpen} day={_dayPopup.IsOpen} places={_places.IsOpen} active={_hasFocus} loaded={target?.IsLoaded} root={target?.XamlRoot != null} visible={target?.Visibility} size={target?.ActualWidth:F1}x{target?.ActualHeight:F1} focus={focus?.GetType().Name}/{focus?.Name} suggestions={Search.IsSuggestionListOpen}\n"));
    }

    private async Task TestWeatherNav(Func<string,FrameworkElement?,Task> shot, Action<int,int> resize)
    {
        int checks=0;
        _vm.Prefs.AutoRefresh=false;
        void Check(bool pass,string msg){
            Probe.Write((pass?"OK ":"FAIL ")+msg);
            if(!pass)throw new InvalidOperationException(msg);
            ++checks;
        }
        async Task Click(Button b, int delay=450){
            if(!b.IsLoaded || b.Visibility!=Visibility.Visible || b.ActualWidth<1 || !b.IsEnabled)
                throw new InvalidOperationException("Unavailable "+b.Name+" "+AutomationProperties.GetName(b));
            ((IInvokeProvider)new ButtonAutomationPeer(b).GetPattern(PatternInterface.Invoke)).Invoke();
            await Task.Delay(delay);
        }
        double X(FrameworkElement e)=>e.TransformToVisual(Root).TransformPoint(new Point()).X;
        double Y(FrameworkElement e)=>e.TransformToVisual(Scroller).TransformPoint(new Point()).Y;
        async Task Size(int w,int h=782){
            Root.Width=double.NaN;
            resize(w,h);await Task.Delay(340);
            if(Root.ActualWidth<w-1){Root.Width=w;await Task.Delay(300);}
            Check(Math.Abs(Root.ActualWidth-w)<1.1,"window "+w+" actual "+Root.ActualWidth);
            Probe.Write($"width={Root.ActualWidth} h={Root.ActualHeight} nav={X(WeatherNav)} left={X(HourlyCard)} inner={PanelWidth} dateCount={DatesInView} tabs={Tabs.Visibility}");
        }
        async Task Open(){
            var prior=(PanelWidth,Scroller.VerticalOffset);
            await Click(_navSmall?SmallNav:NavThumb,255);
            TraceSurface("sidebar-open",NavSurface);
            Check(_navOpen && NavSurface.ActualWidth>=154 && NavSurface.ActualHeight>=180,"expanded "+NavSurface.ActualWidth+"x"+NavSurface.ActualHeight);
            Check(Math.Abs(PanelWidth-prior.PanelWidth)<.1 && Math.Abs(Scroller.VerticalOffset-prior.VerticalOffset)<1,
                $"no reflow on opening {prior.PanelWidth}->{PanelWidth} scroll {prior.VerticalOffset:F1}->{Scroller.VerticalOffset:F1}");
            Check(_navItems.All(i=>((Border)i.Content).ActualHeight>=35 && i.ActualHeight>=40),"highlight and hit target");
        }
        async Task Pick(int i){
            await Click(_navItems[i],700);
            Probe.Write($"route {i} active {_navIndex} y={Scroller.VerticalOffset:F1}/{Scroller.ScrollableHeight:F1} week={Y(WeekCard):F1} hourly={Y(HourlyCard):F1}");
            Check(!_navOpen && _navIndex==i,"target "+NavNames[i]);
            Check(_searchOpenEvents==0 && !Search.IsSuggestionListOpen,"no search flash");
        }
        void Theme(bool dark){
            Root.RequestedTheme=dark?ElementTheme.Dark:ElementTheme.Light;
            Root.Background=Ink(dark?0x19222B:0xEDF2F8);
            Repaint();
        }
        Theme(true);
        await Size(1180);
        Scroller.ChangeView(null,0,null,true);
        await Task.Delay(300);
        Check(_navIndex==0 && WeatherNav.Visibility==Visibility.Visible && NavThumb.ActualWidth==44,"entry visible");
        Check(X(ThumbShape)+ThumbShape.ActualWidth<X(HourlyCard),"no collision");
        await shot("01-home",Root);
        Check(_searchOpenEvents==0,"no suggestions before first gesture");
        _navEnter.Start();await Task.Delay(350);
        Check(_navOpen && !_navByClick && !_navKeyboard,"hover delay opens");
        _navLeave.Start();await Task.Delay(420);
        Check(!_navOpen,"leave delay closes");
        await Open(); await shot("02-menu",Root);await shot("menu",NavSurface);
        await Pick(1);
        Check(Y(HourlyCard)>=-2 && Y(HourlyCard)<25,"hourly alignment");
        await shot("03-hourly",Root);
        await Open();await shot("04-hourly-open",Root);
        await Pick(2);
        Check(Math.Abs(Scroller.ScrollableHeight-Scroller.VerticalOffset)<2 || Y(WeekCard)<15,"last section visible");
        await Open(); await shot("05-details",Root);
        await Click(NavTop,750);
        Check(_navIndex==0 && Scroller.VerticalOffset<2 && !_navOpen,"back to top");
        Scroller.ChangeView(null,Scroller.ScrollableHeight,null,true);
        await Task.Delay(260);
        Check(_navIndex==_sections.Count-1,"scroll-driven selection");
        Scroller.ChangeView(null,0,null,true);await Task.Delay(220);
        Check(_navIndex==0,"scroll-driven return");
        OpenWeatherNav(true,true);await Task.Delay(260);
        TraceSurface("sidebar-escape",NavSurface);
        Check(_navOpen && EscapeView() && !_navOpen,"keyboard dismiss");
        SelectMetric(2);SetHourView(true,false);await Task.Delay(300);
        var selected=_timeline.Samples[_selectedHour].Instant;
        await Open(); await Pick(2); await Open();await Pick(1);
        Check(_list && (int)_metric==2 && _timeline.Samples[_selectedHour].Instant==selected,"preserve list, wind and hour");
        SetHourView(false,false);SelectMetric(0);await Task.Delay(300);
        await Open();await Click(NavRefresh,240);
        for(int i=0;i<155&&_loading;i++)await Task.Delay(120);
        Check(!_loading && !_navOpen && NavRefresh.IsEnabled && _vm.Report!=null,"refresh completes");
        Theme(false);await Task.Delay(280);
        await Open();await shot("06-light",Root);await Pick(0);
        foreach(int width in new[]{1040,800,799,492}){
            await Size(width,width==492?580:730);
            Check(_navSmall==(width<800),"presentation mode "+width);
            if(width>=800)Check(X(NavThumb)+NavThumb.ActualWidth<=X(Hero),"side clearance "+width);
            else Check(SmallNav.Visibility==Visibility.Visible && X(SmallNav)+SmallNav.ActualWidth<X(Search),"title button clearance");
            if(width==1040)Check(Math.Abs(PanelWidth-940)<1,"940 DIP inner width");
            if(width==800)await shot("07-medium",Root);
            if(width==492)await shot("08-narrow",Root);
            await Open();if(width==492)await shot("09-narrow-open",Root);
            await Pick(1);
            await Open();await Pick(2);
            await Open();await Pick(0);
        }
        _testScale=2;Layout();await Size(492,470);
        await Open();
        Check(NavSurface.ActualHeight<Body.ActualHeight && NavSurface.ActualWidth<Body.ActualWidth,"large text fits");
        Check(_navItems.All(b=>{
            var word=(TextBlock)((StackPanel)((Border)b.Content).Child).Children[1];
            return !word.IsTextTrimmed && X(word)+word.ActualWidth<X(NavSurface)+NavSurface.ActualWidth;
        }),"large text labels fit");
        await shot("10-large-text",Root);
        CloseWeatherNav(false);_testScale=0;Layout();
        await Size(1180);Theme(true);Contrast=true;Repaint();
        // The contrast theme applies a one DIP edge on each side before the menu opens.
        for(int i=0;i<18 && Math.Abs(PanelWidth-1078)>.1;i++)await Task.Delay(70);
        Check(Math.Abs(PanelWidth-1078)<.1,"contrast chart border settled");
        await Open();
        Check(NavSurface.Background is Microsoft.UI.Xaml.Media.SolidColorBrush,"contrast fallback");
        CloseWeatherNav(false);Contrast=HighContrastActive();Repaint();
        Check(_searchOpenEvents==0,"search never opened passively");
        await TestSearchIntent(Check);
        Probe.Write($"PASS {checks} sidebar assertions");
    }
}
#endif
