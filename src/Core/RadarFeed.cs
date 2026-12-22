using System.Globalization;
using System.Text.Json;

namespace Oblivious.Core;

// Reflectivity images are time-stamped observations. MET's extrapolation applies only to the selected coordinate.
internal sealed record RadarFrame(long Time,string Path);
internal sealed record NowcastStep(long Time,double Rate);
internal sealed record Nowcast(long Updated,NowcastStep[] Steps)
{
    internal static bool Candidate(double lat,double lon)=>lat is >=54 and <=72 && lon is >=4 and <=32;
    internal static Nowcast Parse(JsonElement root,long clock)
    {
        var properties=root.GetProperty("properties");
        var meta=properties.GetProperty("meta");
        long issued=meta.GetProperty("updated_at").GetDateTimeOffset().ToUnixTimeSeconds();
        if(issued>clock+300 || issued<clock-1200)throw new InvalidDataException("短临资料已过期");
        if(!meta.TryGetProperty("radar_coverage",out var cv)||cv.GetString()!="ok")return new(issued,[]);
        if(meta.GetProperty("units").GetProperty("precipitation_rate").GetString()!="mm/h")throw new InvalidDataException();
        var list=new List<NowcastStep>();
        foreach(var e in properties.GetProperty("timeseries").EnumerateArray()){
            var stamp=e.GetProperty("time").GetDateTimeOffset().ToUnixTimeSeconds();
            if(stamp<issued-300 || stamp>issued+7500 || !e.GetProperty("data").TryGetProperty("instant",out var point)
               || !point.TryGetProperty("details",out var details) || Feeds.Number(details,"precipitation_rate") is not {} rate
               || rate is <0 or >5000)continue;
            if(list.Count>0&&list[^1].Time>=stamp)throw new InvalidDataException("短临时序异常");
            list.Add(new(stamp,rate));
        }
        return new(issued,list.ToArray());
    }
    internal bool Continuous=>Steps.Length>=2 && !Steps.Skip(1).Where((s,i)=>s.Time-Steps[i].Time!=300).Any();
    internal bool JoinsFourHours(RadarFrame[] past)
    {
        if(!Continuous || past.Length<13 || Steps[0].Time-past[^1].Time is <0 or >600 ||
           past[^1].Time-past[0].Time<7200 || Steps[^1].Time-past[^1].Time<7200)return false;
        return !past.Skip(1).Where((p,i)=>p.Time-past[i].Time!=600).Any();
    }
}
internal sealed partial class Feeds
{
    // Smooth bursts on a cache miss. Each city uses one 512-pixel centered tile per observation.
    private static long _nextRadar;
    private static readonly SemaphoreSlim RadarSerial=new(1);
    private static async Task WaitRadarTurn(CancellationToken token){
        await RadarSerial.WaitAsync(token).ConfigureAwait(false);
        try{
            long wait=_nextRadar-Environment.TickCount64;
            if(wait>0)await Task.Delay((int)wait,token).ConfigureAwait(false);
            _nextRadar=Environment.TickCount64+760;
        }finally{RadarSerial.Release();}
    }
    internal static RadarFrame[] RadarIndex(JsonElement root,long clock)
    {
        if(root.GetProperty("host").GetString()!="https://tilecache.rainviewer.com")throw new InvalidDataException("雷达数据源变更");
        var generated=root.GetProperty("generated").GetInt64();
        if(generated>clock+600 || generated<clock-2400)throw new InvalidDataException("雷达清单已过期");
        var frames=new List<RadarFrame>();
        foreach(var item in root.GetProperty("radar").GetProperty("past").EnumerateArray()){
            var time=item.GetProperty("time").GetInt64();
            var path=item.GetProperty("path").GetString()??"";
            if(!path.StartsWith("/v2/radar/",StringComparison.Ordinal)||path.Length is <11 or >64 ||
               !path[10..].All(char.IsAsciiLetterOrDigit)||time>generated+300||time<generated-8400)continue;
            if(frames.Count>0 && time<=frames[^1].Time)continue;
            frames.Add(new(time,path));
        }
        if(frames.Count==0 || frames[^1].Time<clock-2400)throw new InvalidDataException("暂无近时雷达回波");
        return frames.TakeLast(13).ToArray();
    }
    internal async Task<RadarFrame[]> RadarTimesAsync(CancellationToken token)
    {
        var data=await JsonAsync("https://api.rainviewer.com/public/weather-maps.json",TimeSpan.FromMinutes(4),TimeSpan.FromMinutes(22),
            root=>RadarIndex(root,DateTimeOffset.UtcNow.ToUnixTimeSeconds()),token,16).ConfigureAwait(false);
        return data.Value;
    }
    internal static string TileAddress(double lat,double lon,RadarFrame? frame)
    {
        if(!double.IsFinite(lat) || !double.IsFinite(lon)||Math.Abs(lat)>84.9 || Math.Abs(lon)>180)throw new ArgumentOutOfRangeException();
        var path=frame?.Path??"/v2/coverage/0";
        var coord=FormattableString.Invariant($"{lat:F4}/{lon:F4}");
        return "https://tilecache.rainviewer.com"+path+"/512/7/"+coord+(frame==null?"/0/0_0.png":"/2/1_1.png");
    }
    internal static byte[] CheckTile(byte[] bytes){
        if(bytes.Length is <26 or >2097152 || !bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}) ||
            !bytes.AsSpan(12,4).SequenceEqual("IHDR"u8) ||
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16,4))!=512 ||
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20,4))!=512)
            throw new InvalidDataException("雷达图块无效");
        return bytes;
    }
    internal async Task<byte[]> RadarPngAsync(MapRegion area,RadarFrame? frame,CancellationToken token)
    {
        var duration=frame==null?TimeSpan.FromHours(18):TimeSpan.FromHours(3);
        var data=await ReadAsync(TileAddress(area.City.Latitude,area.X,frame),duration,duration,CheckTile,token,16).ConfigureAwait(false);
        return data.Value;
    }
    internal async Task<Nowcast> ShortAsync(double lat,double lon,CancellationToken token)
    {
        if(!Nowcast.Candidate(lat,lon))return new(0,[]);
        var url=FormattableString.Invariant($"https://api.met.no/weatherapi/nowcast/2.0/complete?lat={lat:F4}&lon={lon:F4}");
        var result=await JsonAsync(url,TimeSpan.FromMinutes(5),TimeSpan.FromMinutes(5),
            root=>Nowcast.Parse(root,DateTimeOffset.UtcNow.ToUnixTimeSeconds()),token,14).ConfigureAwait(false);
        return result.Value;
    }
}
