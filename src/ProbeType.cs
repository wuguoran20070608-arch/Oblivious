#if VERIFY
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Oblivious.Core;

namespace Oblivious;

public sealed partial class MainWindow
{
    // Exercise the actual glyph widths on our visible readouts without touching the Windows setting.
    private async Task ExerciseType(Func<string,FrameworkElement?,Task> shot,Action<int,int> resize)
    {
        var live=_vm.Report!;
        _vm.Prefs.Fahrenheit=true;
        var readouts=new[]{Place,Temp,Condition,Feels,WindReading,Today,Summary,Updated,ExitLabel,ExpandText,DemoCaption};
        int pass=0,errors=0;
        foreach(var (width,scale) in new[]{(500,2d),(500,1.5),(660,2),(780,2),(960,1.5),(1180,2),
            (490,2.25),(500,1.25),(660,1.5),(780,2.25),(840,2),(960,2),(1180,2.25)})
        {
            _testScale=scale;
            resize(width,830);
            Layout();
            Apply(live with {City=live.City with{Name="大兴安岭地区呼中气象观测站"},WindSpeed=110.4,
                Temperature=-32.7,FeelsLike=-47.1,Code=75,WindDirection=315,
                Days=[live.Days[0] with{Low=-40,High=-26},..live.Days.Skip(1)]});
            await Task.Delay(440);
            var fonts=readouts.Select(t=>t.FontSize).ToArray();
            for(int i=0;i<fonts.Length;i++)readouts[i].FontSize=fonts[i]*scale;
            await Task.Delay(350);
            Rect Box(FrameworkElement item) => item.TransformToVisual(Hero).TransformBounds(new Rect(0,0,item.ActualWidth,item.ActualHeight));
            var hero=Box(Hero);var status=Box(Readings);var tools=Box(HeroHeader);var human=Box(TravelerTarget);var foot=Box(BottomLine);
            bool ok=status.Right<=human.Left-2 && status.Top>=tools.Bottom-1 && status.Bottom<foot.Top &&
                Box(Star).Right<Box(SceneTools).Left-1 && Box(SceneTools).Right<hero.Width && status.Left>=0;
            Probe.Write(FormattableString.Invariant($"{(ok?"OK":"FAIL")} enlarged glyphs width {width} x{scale} clearance {human.Left-status.Right:F1} top {status.Top-tools.Bottom:F1} bottom {foot.Top-status.Bottom:F1}"));
            if(!ok)errors++;else pass++;
            await shot("type-"+width+"-"+(int)(100*scale),Hero);
            for(int i=0;i<fonts.Length;i++)readouts[i].FontSize=fonts[i];
        }
        _testScale=0;
        if(errors!=0)throw new Exception($"Failed {errors} enlarged readouts");
        Probe.Write($"PASS {pass} enlarged readouts");
    }
}
#endif
