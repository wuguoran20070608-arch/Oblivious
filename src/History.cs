using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Oblivious.Core;

namespace Oblivious;
public sealed partial class MainWindow
{
    private DailyBook? _daily;
    private bool _historyStarted,_historyBusy,_normalsBusy;
    private string? _historyIssue, _climateIssue;
    private static readonly SemaphoreSlim LongArchives=new(1);
    private static long _nextArchive;
    partial void SetupCalendar()
    {
        Monthly.ForecastIcon=ForecastIcon;
        Monthly.CanOpen=d=>_vm.Report!=null && _timeline.FindDate(d.ToDateTime(TimeOnly.MinValue)) is >=0 and var index &&
            _timeline.Dates[index].Range.Count>0;
        Monthly.Requested=(d,button)=>JumpToHour(button,_timeline.FindDate(d.ToDateTime(TimeOnly.MinValue)),ForecastMetric.Overview);
        Monthly.ClimateRequested=()=>{
            if(_historyBusy || _normalsBusy)return;
            if(_historyIssue!=null)_=LoadCalendar();
            else _=FetchNormals();
        };
        SetupTrends();
    }
    partial void RegisterCalendar()
    {
        _sections.Add(new("月度天气","\uE8BF",Monthly.CalAnchor,()=>Monthly.StartFocus));
        _sections.Add(new("天气概况","\uE9D2",Monthly.OverviewAnchor,()=>Monthly.HelpFocus));
        RegisterTrends();
    }
    partial void StartCalendar(Weather weather,bool changed)
    {
        _historyStarted=_historyBusy=_normalsBusy=false;
        CancelTrendLoad();
        _historyIssue=_climateIssue=null;
        Trends.SetStatus("");
        var next=new DailyBook(weather);
        if(changed)_loadedYears.Clear();
        else if(_daily!=null){
            _loadedYears.Remove(next.Today.Year);
            next.Stale=_daily.Stale;
            next.Merge(_daily.Rows.Values.Where(r=>r.source<=Basis.Archive));
            foreach(var item in _daily.Normals)next.Normals[item.Key]=item.Value;
        }
        _daily=next;
        RenderBook(changed);
    }
    private void RenderBook(bool reset=false)
    {
        if(_daily==null || _closed || _vm.Report is not {} weather)return;
        LayoutCalendar();
        Monthly.SetSource(_daily,weather,reset);
        CalendarStatus();
        SetTrendBook(_daily,reset);
    }
    private void CalendarStatus()
    {
        if(_daily==null || _vm.Report is not {} w)return;
        var source=(w.IsCached?"缓存 · ":"")+w.City.Name+"  ·  Open-Meteo / ERA5  ·  ";
        string? action=null;
        var msg=_historyBusy?"正在载入历史天气…":
            _normalsBusy?"正在加载 1991–2020 年资料，分批请求约需一到两分钟…":
            _historyIssue ?? _climateIssue ?? (_daily.HasClimate?"平均值依据 1991–2020 年同期资料。":"超出预报范围的日期可加载 1991–2020 年同期资料。");
        if(!_historyBusy && !_normalsBusy)action=_historyIssue!=null?"重试":_climateIssue!=null?"重试常年值":!_daily.HasClimate?"加载常年值":null;
        Monthly.ReportStatus(source+msg+(_daily.Stale?"  ·  使用历史缓存":""),action);
    }
    private HighContrastPalette? _calendarPalette;
    partial void LayoutCalendar()
    {
        if(Contrast)_calendarPalette??=new(_ui);
        else _calendarPalette=null;
        Monthly.Configure(!Dark,_vm.Prefs.Fahrenheit,_calendarPalette,TextScale);
        LayoutTrends();
    }
    partial void UpdateCalendarViewport(bool active)
    {
        var need=NearSection(Monthly);
        IncludeTrendArea(ref need);
        if(active && need && !_historyStarted)_=LoadCalendar();
    }
    private async Task LoadCalendar()
    {
        if (_historyBusy || _normalsBusy || _closed || _daily == null || _vm.Report is not { } w) return;
        var version = _epoch;
        var ct = _cityToken;
        var city = w.City;
        CancelTrendLoad();
        bool revalidate = _historyIssue != null;
        _historyStarted = _historyBusy = true;
        _historyIssue = null;
        CalendarStatus();
        Trends.SetStatus("正在加载历史资料…");
        var book = _daily.Copy();
        try
        {
            if (!book.HasClimate)
            {
                var path = ClimateStore.FileName(_vm.Storage, city, w.TimeZone);
                await Task.Run(() =>
                {
                    try { book.AddPack(city, w.TimeZone); }
                    catch (Exception ex) when (Feeds.Recoverable(ex)) { ct.ThrowIfCancellationRequested(); }
                    if (!book.HasClimate) ClimateStore.ReadInto(path, book, ct);
                }, ct);
                if (!_batch.Accept(version, city)) return;
                // The bundled or cached reference is complete. Do not wait for the live archive.
                if (book.HasClimate) { _daily = book; RenderBook(); }
            }
            var last = book.Today.AddDays(-1);
            // ERA5 is published with a delay. Fill the gap exclusively with labelled archived forecasts.
            var first = book.Today.AddYears(-1);
            var past = ReadPeriod(w, first, last, false, ct, revalidate);
            var gap = ReadPeriod(w, last.AddDays(-11), last, true, ct, revalidate);
            var results = await Task.WhenAll(past, gap);
            if (!_batch.Accept(version, city)) return;
            book.Stale = results.Any(r => r?.Stale == true) ||
                (book.Stale && results.Any(r => r == null));
            foreach (var result in results)
                if (result != null) book.Merge(result.Value);
            if (results.Any(r => r == null) || !book.Covers(first, last)) _historyIssue = "部分历史资料暂缺。";
            _daily = book;
            RenderBook();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception e) when (Feeds.Recoverable(e))
        {
            if (_batch.Accept(version, city)) _historyIssue = "历史资料暂时无法更新。";
        }
        finally
        {
            if (_batch.Accept(version, city))
            {
                _historyBusy = false;
                CalendarStatus();
                CheckTrendRange();
            }
        }
    }
    private async Task<FeedResult<Daily[]>?> ReadPeriod(Weather w, DateOnly start, DateOnly last, bool archive, CancellationToken ct, bool revalidate)
    {
        try { return await _feeds.PastAsync(w.City, w.TimeZone, start, last, archive, ct, revalidate); }
        catch (Exception e) when (Feeds.Recoverable(e))
        {
            ct.ThrowIfCancellationRequested();
#if VERIFY
            Probe.Write($"History {start:yyyy-MM-dd}..{last:yyyy-MM-dd}: {e.GetType().Name} {(e as System.Net.Http.HttpRequestException)?.StatusCode}");
#endif
            return null;
        }
    }
    private async Task FetchNormals()
    {
        if(_historyBusy || _normalsBusy || _daily==null || _vm.Report is not {} w)return;
        var version=_epoch;var ct=_cityToken;
        CancelTrendLoad();
        bool revalidate=_climateIssue!=null;
        _normalsBusy=true;_climateIssue=null;CalendarStatus();
        Trends.SetStatus("正在加载常年资料…");
        try{
            var observations=new List<Daily>();
            foreach(int year in new[]{1991,2006}){
                await LongArchives.WaitAsync(ct);
                try{
                    var delay=_nextArchive-Environment.TickCount64;
                    if(delay>0)await Task.Delay(TimeSpan.FromMilliseconds(delay),ct);
                    _nextArchive=Environment.TickCount64+65000;
                    var res=await _feeds.PastAsync(w.City,w.TimeZone,new(year,1,1),new(year+14,12,31),false,ct,revalidate);
                    observations.AddRange(res.Value);
                }finally{LongArchives.Release();}
            }
            if(!_batch.Accept(version,w.City))return;
            var book=_daily.Copy();
            var path=ClimateStore.FileName(_vm.Storage,w.City,w.TimeZone);
            await Task.Run(async () =>
            {
                if(!ClimateStore.Complete(observations))throw new InvalidDataException();
                book.Merge(observations);
                book.Climate();
                if(!book.HasClimate)throw new InvalidDataException();
                await ClimateStore.SaveAsync(path,observations,ct).ConfigureAwait(false);
            },ct);
            if(!_batch.Accept(version,w.City))return;
            _daily=book;
            RenderBook();
        }
        catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(Exception e)when(Feeds.Recoverable(e)){
            if(_batch.Accept(version,w.City))_climateIssue="常年资料暂不可用，请稍后重试。";
        }
        finally{
            if(_batch.Accept(version,w.City)){
                _normalsBusy=false;
                CalendarStatus();
                CheckTrendRange();
            }
        }
    }
    partial void SetupTrends();
    partial void RegisterTrends();
    partial void SetTrendBook(DailyBook book,bool reset);
    partial void LayoutTrends();
    partial void IncludeTrendArea(ref bool need);
    partial void CheckTrendRange();
}
