#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace Oblivious;
public sealed partial class MainWindow
{
    private async Task AuditResponsiveFocus(Action<int,int> resize)
    {
        _timer.Stop();
        _vm.Prefs.Quality=Core.MotionQuality.Still;
        int failures=0;
        Ensure34(!SearchFocused(),"loaded dashboard leaves search unfocused");
        await Size34(resize,1180,730);
        Ensure34(Refresh.Focus(FocusState.Keyboard),"focus refresh");
        await Press34(Refresh,700);
        Ensure34(Refresh.FocusState==FocusState.Keyboard && !SearchFocused(),"keyboard refresh stays on refresh");
        async Task Follow(Control from,Control to,int width,string label)
        {
            Ensure34(from.Focus(FocusState.Keyboard),label+" initial focus");
            await Task.Delay(130);
            await Size34(resize,width,730);
            await Task.Delay(260);
            var active=(FocusManager.GetFocusedElement(Root.XamlRoot) as FrameworkElement)?.Name;
            bool retained=to.FocusState==FocusState.Keyboard && !SearchFocused();
            if(!retained)failures++;
            Probe.Write($"{(retained?"OK":"ISSUE")} {label} active={active} target={to.Name} focus={to.FocusState}");
        }
        await Size34(resize,1320,730);
        await Route34(1);
        var tab=(Button)Tabs.Children[(int)_metric];
        await Follow(tab,MetricPicker,720,"weather metric to compact picker");
        await Follow(MetricPicker,tab,1320,"compact picker to selected metric");
        await Follow(NavThumb,SmallNav,799,"rail to title menu");
        await Follow(SmallNav,NavThumb,800,"title menu to rail");
        Ensure34(_searchOpenEvents==0,"no unintended search during resize");
        BeginSearch();
        await Task.Delay(300);
        Ensure34(SearchFocused() && Search.IsSuggestionListOpen,"explicit search active");
        await LoadCityAsync(_vm.Target,automatic:true);
        await Task.Delay(320);
        Ensure34(SearchFocused() && Search.IsSuggestionListOpen,"auto refresh preserves a deliberate search");
        DismissSearch();
        if(failures!=0)throw new InvalidOperationException($"{failures} keyboard destinations lost");
        Probe.Write($"PASS {_checks34} responsive focus checks");
    }
}
#endif
