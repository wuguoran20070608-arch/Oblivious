#if VERIFY
using Microsoft.UI.Xaml;
using Oblivious.Core;
using System.Net.Http;
namespace Oblivious;
public sealed partial class MainWindow
{
    private async Task TestSearchIntent(Action<bool,string> check)
    {
        for(int turn=0;turn<20;turn++) {
            OpenWeatherNav(turn%2==0,true);
            check(_navOpen,"open "+turn);
            SelectNavSection(turn%_sections.Count);
            await Task.Delay(80);
            check(!Search.IsSuggestionListOpen && _searchOpenEvents==0,"navigate without search "+turn);
        }
        await Task.Delay(620);
        Search.Focus(FocusState.Keyboard);
        await Task.Delay(120);
        check(_searchOpenEvents==0,"focusing alone must not open a list");
        BeginSearch();
        await Task.Delay(210);
        check(Search.ItemsSource is City[] {Length:>0} && Search.IsSuggestionListOpen, "active empty search");
        check(DismissSearch() && Search.ItemsSource==null,"Escape clears active results");
        Search.Text="武汉";
        await SearchAsync("武汉",false);
        check(Search.ItemsSource is City[]{Length:>0} list && list[0].Name.Contains("武汉"),"intentional search results");
        DismissSearch();
        foreach(string outcome in new[]{"success","exception","cancelled","empty"}) {
            var reply=new TaskCompletionSource<City[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            _testLookup=(_,_)=>reply.Task;
            Search.Focus(FocusState.Keyboard);
            Search.Text="延时";
            var task=SearchAsync("延时",true);
            check(!task.IsCompleted,"controlled lookup in flight");
            OpenWeatherNav(true,true);
            SelectNavSection(1);
            var n=_searchOpenEvents;
            if (outcome=="exception")reply.SetException(new HttpRequestException("delayed probe"));
            else if(outcome=="cancelled")reply.SetCanceled();
            else if(outcome=="empty")reply.SetResult([]);
            else reply.SetResult([WeatherService.Popular[1]]);
            await task;
            await Task.Delay(500);
            check(n==_searchOpenEvents && !Search.IsSuggestionListOpen && Search.ItemsSource==null && _vm.Report?.City.Id==WeatherService.Wuhan.Id,
                $"generation guard ({outcome})");
        }
        _testLookup=null;
        Search.Text="";
    }
}
#endif
