using Microsoft.UI.Xaml;
using Oblivious.Core;

namespace Oblivious;
public sealed partial class MainWindow
{
    partial void SetupTrends()
    {
        Monthly.TrendRequested=d=>{
            Trends.SelectPeriod(d.Year,d.Month);
            Scroller.UpdateLayout();
            SelectNavSection(_sections.FindIndex(s=>s.Anchor==Trends));
        };
        Trends.CanOpen=Monthly.CanOpen;
        Trends.DateRequested=Monthly.Requested;
        Trends.PeriodChanged=CheckTrendRange;
        Trends.RetryRequested=()=>{
            if(Trends.SelectedYear==0)_=LoadCalendar();
            else CheckTrendRange(revalidate: true);
        };
    }
    partial void RegisterTrends()
    {
        _sections.Add(new("月度天气趋势","\uE9D2",Trends,()=>Trends.YearPicker));
        _sections.Add(new("天气信息","\uE946",Trends.InfoSection,()=>Trends.InfoTarget));
        _sections.Add(new("每日摘要","\uE8A5",Trends.SummarySection,()=>Trends.SummaryTarget));
    }
    partial void LayoutTrends()=>Trends.Configure(!Dark,_vm.Prefs.Fahrenheit,_calendarPalette,TextScale);
    partial void SetTrendBook(DailyBook book,bool reset)=>Trends.SetBook(book,reset);
    partial void IncludeTrendArea(ref bool need)=>need|=NearSection(Trends);
    // At most one year belongs to the selected period. Requests for other years
    // must not repaint the visible selection or overwrite a newer city snapshot.
    private CancellationTokenSource? _yearLoad;
    private int _loadingYear;
    private readonly Dictionary<int, bool> _loadedYears = new();

    private void CancelTrendLoad()
    {
        var old = _yearLoad;
        _yearLoad = null;
        old?.Cancel();
    }
    partial void CheckTrendRange() => CheckTrendRange(revalidate: false);
    private void CheckTrendRange(bool revalidate)
    {
        if (_daily == null || _closed || _historyBusy || _normalsBusy || !_historyStarted) return;
        int year = Trends.SelectedYear;
        if (_yearLoad != null && _loadingYear == year)
        {
            Trends.SetStatus($"正在更新 {year} 年历史数据…");
            return;
        }
        CancelTrendLoad();
        if (year == 0)
        {
            Trends.SetStatus(_historyIssue ?? (_daily.Stale ? "使用历史缓存" : ""), _historyIssue != null);
            return;
        }
        var from = new DateOnly(year, 1, 1);
        var until = year >= _daily.Today.Year ? _daily.Today.AddDays(-1) : new DateOnly(year, 12, 31);
        if (from > until) { Trends.SetStatus(""); return; }
        if (_loadedYears.TryGetValue(year, out bool stale))
        {
            Trends.SetStatus(stale ? "使用历史缓存" : "");
            return;
        }
        // Endpoint presence alone doesn't exclude a missing day in the middle.
        if (_daily.Covers(from, until))
        {
            Trends.SetStatus(_daily.Stale && until >= _daily.Today.AddYears(-1) ? "使用历史缓存" : "");
            return;
        }
        _ = LoadTrendRange(year, from, until, revalidate);
    }
    private async Task LoadTrendRange(int year, DateOnly from, DateOnly until, bool revalidate)
    {
        if (_vm.Report is not { } w || _daily == null) return;
        long version = _epoch;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_cityToken);
        _yearLoad = request;
        _loadingYear = year;
        var ct = request.Token;
        Trends.SetStatus($"正在更新 {year} 年历史数据…");
        try
        {
            await Task.Delay(160, ct);
            var result = await ReadPeriod(w, from, until, false, ct, revalidate);
            if (ct.IsCancellationRequested || _yearLoad != request || !_batch.Accept(version, w.City)
                || Trends.SelectedYear != year) return;
            if (result == null)
            {
                Trends.SetStatus($"{year} 年历史资料暂不可用。", true);
                return;
            }
            _daily.Merge(result.Value);
            if (_daily.Covers(from, until))
            {
                _loadedYears[year] = result.Stale;
                Trends.SetStatus(result.Stale ? "使用历史缓存" : "");
            }
            else Trends.SetStatus($"{year} 年部分历史资料暂缺。", true);
            Trends.SetBook(_daily, false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { if (_yearLoad == request) _yearLoad = null; }
    }
}
