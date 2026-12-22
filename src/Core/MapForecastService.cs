using System.Globalization;
using System.Text.Json;

namespace Oblivious.Core;
internal sealed partial class Feeds
{
    private static readonly string[] RegionalFields=["temperature_2m","precipitation","wind_speed_10m",
        "cloud_cover","relative_humidity_2m","visibility","pressure_msl","dew_point_2m","snowfall","wind_direction_10m"];
    private sealed record FrameBlock(long[] Times,float[][] Values);
    private static FrameBlock[] ReadFrames(JsonElement root,int count,bool air)
    {
        var locations=root.ValueKind==JsonValueKind.Array?root.EnumerateArray().ToArray():[root];
        if(locations.Length!=count)throw new InvalidDataException("区域数据数量不匹配");
        return locations.Select(location=>{
            var h=location.GetProperty("hourly");
            var times=h.GetProperty("time").EnumerateArray().Select(t=>t.GetInt64()).ToArray();
            if(times.Length is <2 or >312 || times.Skip(1).Where((t,i)=>t<=times[i]).Any())throw new InvalidDataException("区域时次无效");
            float[] Column(string field)
            {
                var a=Enumerable.Repeat(float.NaN,times.Length).ToArray();
                if(!h.TryGetProperty(field,out var column) || column.ValueKind!=JsonValueKind.Array)return a;
                int i=0;
                foreach(var value in column.EnumerateArray()){
                    if(i==a.Length)break;
                    if(Number(value) is {} v && v is >=-150 and <=1000000){
                        if(field=="visibility")v/=1000;
                        if(field is "temperature_2m" or "dew_point_2m" || v>=0)
                            a[i]=(float)v;
                    }
                    i++;
                }
                return a;
            }
            var values=air?[Column("us_aqi")]:RegionalFields.Select(Column).ToArray();
            if(!air && values[0].All(float.IsNaN))throw new InvalidDataException("无气温网格");
            return new FrameBlock(times,values);
        }).ToArray();
    }
    private async Task<(FrameBlock[] Values,DateTimeOffset Captured,bool Stale)> RegionData(MapRegion region,bool air,CancellationToken token)
    {
        var chunks=region.Points.Chunk(32).ToArray();
        async Task<FeedResult<FrameBlock[]>> Query(MapPoint[] slice)
        {
            string C(double v)=>v.ToString("0.#####",CultureInfo.InvariantCulture);
            var query=(air?"https://air-quality-api.open-meteo.com/v1/air-quality?":"https://api.open-meteo.com/v1/forecast?")+
                "latitude="+string.Join(",",slice.Select(q=>C(q.Lat)))+"&longitude="+string.Join(",",slice.Select(q=>C(q.Lon)))+
                "&hourly="+(air?"us_aqi":string.Join(",",RegionalFields))+
                "&timezone="+Uri.EscapeDataString(region.Zone)+"&forecast_days="+(air?"5":"10")+"&timeformat=unixtime";
            return await JsonAsync(query,TimeSpan.FromMinutes(air?40:18),TimeSpan.FromHours(48),
                root=>ReadFrames(root,slice.Length,air),token,26).ConfigureAwait(false);
        }
        var data=await Task.WhenAll(chunks.Select(Query)).ConfigureAwait(false);
        var times=data.Select(v=>v.Fetched).ToArray();
        if(times.Max()-times.Min()>TimeSpan.FromMinutes(25))throw new InvalidDataException("区域数据批次不同");
        return (data.SelectMany(v=>v.Value).ToArray(),times.Min(),data.Any(v=>v.Stale));
    }
    private static float[] Align(FrameBlock block,int layer,long[] frames)
    {
        if(block.Times.SequenceEqual(frames))return block.Values[layer];
        var seq=block.Values[layer];
        // Air products are hourly. Match the most recent effective hour, not a future frame.
        int Match(long t){
            var k=Array.BinarySearch(block.Times,t);
            if(k>=0)return k;
            if(block.Values.Length!=1)return -1;
            k=~k-1;
            return k>=0 && t-block.Times[k]<3600?k:-1;
        }
        return frames.Select(t=>Match(t) is >=0 and var j?seq[j]:float.NaN).ToArray();
    }
    public async Task<RegionalForecast> RegionAsync(City city,string zone,long current,CancellationToken token)
    {
        var region=await Task.Run(()=>new MapRegion(city,zone),token).ConfigureAwait(false);
        var terrain=await Task.Run(region.ReadVectors,token).ConfigureAwait(false);
        var (data,fetched,stale)=await RegionData(region,false,token).ConfigureAwait(false);
        var frames=data[0].Times;
        var result=new MapSample[data.Length];
        for(int i=0;i<data.Length;i++){
            var source=region.Points[i];
            var values=new float[11][];
            for(int layer=0;layer<9;layer++)values[layer]=Align(data[i],layer,frames);
            values[RegionalForecast.Air]=Enumerable.Repeat(float.NaN,frames.Length).ToArray();
            values[RegionalForecast.Bearing]=Align(data[i],9,frames);
            result[i]=new(source.Lon,source.Lat,source.Name,values);
        }
        token.ThrowIfCancellationRequested();
        return new(region,terrain,frames,result,current,fetched,stale||current>frames[^1]+3600||current<frames[0]-3600);
    }
    public async Task<(float[][] Values,bool Stale)> AirGridAsync(RegionalForecast source,CancellationToken token)
    {
        var (data,_,stale)=await RegionData(source.Region,true,token).ConfigureAwait(false);
        return (data.Select(p=>Align(p,0,source.Epochs)).ToArray(),stale);
    }
}
