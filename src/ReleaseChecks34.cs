using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Media.Imaging;
using Oblivious.Core;
using static Oblivious.Core.WeatherService;

namespace Oblivious;
public sealed partial class MainWindow
{
    private sealed record InstalledAssets(bool Ready,int Pages,int ClimateCells,int VectorLayers,int ClosedTracks);
    private static InstalledAssets CheckOfflineAssets()
    {
        string[] pages=["App.xbf","MainWindow.xbf","MonthlyView.xbf","TrendView.xbf","AtlasView.xbf","Oblivious.pri"];
        var count=pages.Count(p=>new FileInfo(Path.Combine(AppContext.BaseDirectory,p)) is {Exists:true,Length:>0});
        var today=DateOnly.FromDateTime(DateTime.UtcNow);
        var packs=0;
        foreach(var city in Popular.Take(3)){
            var book=new DailyBook(today,today);
            if(book.AddPack(city,"Asia/Shanghai"))packs+=book.Normals.Count;
        }
        var area=new MapRegion(Wuhan,"Asia/Shanghai");
        var terrain=area.ReadVectors();
        var tracks=HazardData.History().Count(h=>HazardData.SavedTrack(h)?.Length>0);
        return new(count==6 && packs==3*366 && terrain.ContainsKey("motorway") && area.Districts.Count>0 &&
            OverlayData.World.Value.Length>0 && tracks>0,count,packs,terrain.Count,tracks);
    }
    private sealed record AddedChecks(bool Ready,string[] Sections,int Cards,int ClimateCells,int MapHours,int Layers,
        bool AirLoaded,int SummaryRows,bool SearchClosed,bool MapExpanded,int RenderedSections);
    private async Task<AddedChecks> CheckSectionsRelease()
    {
        _vm.Prefs.AutoRefresh=false;
        var labels=NavNames;
        int rendered=0,rows=0;
        bool enlarged=false;
        AddedChecks Result(bool ready)=>new(ready,labels,_tiles.Count,_daily?.Normals.Count??0,WeatherMap.Region?.Times.Length??0,
            Layer.List.Length,_air!=null,rows,!Search.IsSuggestionListOpen,enlarged,rendered);
        if(_vm.Report==null || _sections.Count!=10 || _tiles.Count!=12 || TileNames[0]!="温度" || TileNames[5]!="湿度" ||
           labels[^1]!="每日摘要" || _navItems.Any(b=>AutomationProperties.GetName(b).Length<2))return Result(false);
        async Task<bool> Visit(int i)
        {
            SelectNavSection(i);
            await Task.Delay(InteractiveMotion?540:160);
            if(i==3)for(int j=0;j<175 && (!_airStarted||_airBusy);j++)await Task.Delay(100);
            if(i==4)for(int j=0;j<420 && (!_mapAttempted||_mapBusy);j++)await Task.Delay(100);
            if(i==5)for(int j=0;j<480 && (!_historyStarted||_historyBusy);j++)await Task.Delay(100);
            var element=_sections[i].Anchor;
            if(_navIndex!=i || !element.IsLoaded || element.ActualWidth<100 || element.ActualHeight<5 || Search.IsSuggestionListOpen)return false;
            var frame=new RenderTargetBitmap();
            await frame.RenderAsync(element);
            if(frame.PixelWidth<90 || frame.PixelHeight<5)return false;
            rendered++;
            return true;
        }
        try{
            for(int i=0;i<_sections.Count;i++){
                if(!await Visit(i))return Result(false);
                if(i==4){
                    if(!WeatherMap.HasForecast || WeatherMap.Region?.Region.City.Id!=_vm.Report.City.Id)return Result(false);
                    ShowFullAtlas(true);await Task.Delay(240);
                    enlarged=_atlasFull && MapOverlay.Child==WeatherMap && WeatherMap.InViewport;
                    ShowFullAtlas(false);await Task.Delay(260);
                    if(!enlarged || !Scroller.IsEnabled || MapHost.Child!=WeatherMap || _atlasFull)return Result(false);
                }
                if(i==5 && (_daily==null || !_daily.HasClimate || !Monthly.CanOpen(_daily.Today) ||
                   Monthly.Selection!=_daily.Start || Monthly.DayButtons.Count(b=>b.IsTabStop)!=1))return Result(false);
            }
            if(_daily==null)return Result(false);
            var series=new Series(_daily);
            rows=Series.Summary(series.Range(0,0),false).Length;
            if(rows!=4 || _air==null || _tiles.Any(t=>t.Image.Source==null))return Result(false);
            return Result(true);
        }finally{
            if(_atlasFull)ShowFullAtlas(false,false);
            SelectNavSection(0);await Task.Delay(620);
        }
    }
}
