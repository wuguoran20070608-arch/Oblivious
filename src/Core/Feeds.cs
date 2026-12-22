using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Globalization;

namespace Oblivious.Core;

internal sealed record FeedResult<T>(T Value, DateTimeOffset Fetched, bool Stale) where T:class;
internal sealed record AirReading(long Time, double Index, double? Pm25, double? Pm10, double? Ozone,
    double? Nitrogen, double? Sulphur, double? Carbon)
{
    public int Level=>Index switch { <=50=>0, <=100=>1, <=150=>2, <=200=>3, <=300=>4, _=>5 };
    internal static string Grade(double index) => index switch
        { <=50=>"优", <=100=>"中等", <=150=>"敏感人群不健康", <=200=>"不健康", <=300=>"很不健康", _=>"危险" };
    internal static AirReading Parse(JsonElement root)
    {
        var c=root.GetProperty("current");
        var value=Feeds.Number(c,"us_aqi") ?? throw new InvalidDataException("空气质量暂缺");
        if(value is <0 or >3000 || !c.GetProperty("time").TryGetInt64(out var t) || t is <0 or >32503680000)
            throw new InvalidDataException("空气质量数据格式无效");
        double? Field(string key)=>Feeds.Number(c,key) is >=0 and var d ? d : null;
        return new(t,Math.Round(value),Field("pm2_5"),Field("pm10"),Field("ozone"),
            Field("nitrogen_dioxide"),Field("sulphur_dioxide"),Field("carbon_monoxide"));
    }
}

// Each cache key includes the full public query: coordinates, metric, model, range and time zone.
// A stale fallback carries both its actual time and a flag. Cancellation never returns a stale result.
internal sealed partial class Feeds
{
    internal const string Product="ObliviousWeather/3.4 (+https://github.com/wuguoran20070608-arch/Oblivious)";
    private const int Limit=12*1024*1024;
    private static HttpClient CreateHttp()
    {
        var h=new HttpClient(new SocketsHttpHandler {
            AutomaticDecompression=DecompressionMethods.All, PooledConnectionLifetime=TimeSpan.FromMinutes(4),
            MaxConnectionsPerServer=3, ConnectTimeout=TimeSpan.FromSeconds(9)
        }) {Timeout=TimeSpan.FromSeconds(36),MaxResponseContentBufferSize=Limit};
        h.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",Product);
        return h;
    }
    private static readonly HttpClient Shared=CreateHttp();
    private static readonly SemaphoreSlim Network=new(3);
    private static readonly SemaphoreSlim[] Gate=Enumerable.Range(0,37).Select(_=>new SemaphoreSlim(1)).ToArray();
#if VERIFY
    public int HttpRequests;
#endif
    private readonly string _path;
    private readonly HttpClient _client;
    private readonly ForecastCooldown _cooldown;
    public Feeds(string storage, HttpClient? client=null, ForecastCooldown? cooldown=null)
    {
        _path=Path.Combine(storage,"Cache","Weather34");
        _client=client??Shared;
        _cooldown=cooldown??new ForecastCooldown(TimeProvider.System);
    }
    internal static double? Number(JsonElement field) =>
        field.ValueKind==JsonValueKind.Number && field.TryGetDouble(out var d) && double.IsFinite(d)?d:null;
    internal static double? Number(JsonElement obj,string name) =>
        obj.TryGetProperty(name,out var v)?Number(v):null;
    internal static string Coords(City city)=>FormattableString.Invariant($"latitude={city.Latitude:F5}&longitude={city.Longitude:F5}");
    internal static bool Recoverable(Exception e) => e is IOException or UnauthorizedAccessException or System.Xml.XmlException or
        HttpRequestException or OperationCanceledException or JsonException or InvalidDataException or ArgumentException or
        FormatException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or OverflowException;
    public Task<FeedResult<AirReading>> AirAsync(City city,CancellationToken token) =>
        JsonAsync("https://air-quality-api.open-meteo.com/v1/air-quality?"+Coords(city)+
        "&current=us_aqi,pm2_5,pm10,ozone,nitrogen_dioxide,carbon_monoxide,sulphur_dioxide&timeformat=unixtime",
        TimeSpan.FromMinutes(35),TimeSpan.FromHours(36),AirReading.Parse,token,12);

    internal Task<FeedResult<T>> JsonAsync<T>(string url,TimeSpan age,TimeSpan fallback,
        Func<JsonElement,T> parse,CancellationToken token,int seconds=30) where T:class =>
        ReadAsync(url,age,fallback,bytes=>{
            using var doc=JsonDocument.Parse(bytes);
            return parse(doc.RootElement);
        },token,seconds);

    internal async Task<FeedResult<T>> ReadAsync<T>(string url,TimeSpan age,TimeSpan fallback,
        Func<byte[],T> parse,CancellationToken token,int seconds=25,bool emptyFeatures=false) where T:class
    {
        token.ThrowIfCancellationRequested();
        var key=SHA256.HashData(Encoding.UTF8.GetBytes("v1|"+url));
        string file=Path.Combine(_path,Convert.ToHexString(key)+".bin");
        var gate=Gate[key[0]%Gate.Length];
        await gate.WaitAsync(token).ConfigureAwait(false);
        try {
            FeedResult<T>? cached=null;
            try {
                var info=new FileInfo(file);
                if (info.Exists && info.Length is >0 and <=Limit) {
                    var when=new DateTimeOffset(info.LastWriteTimeUtc);
                    var diff=DateTimeOffset.UtcNow-when;
                    if(diff>=TimeSpan.Zero && diff<=fallback){
                        var bytes=await File.ReadAllBytesAsync(file,token).ConfigureAwait(false);
                        cached=new(parse(bytes),when,diff>age);
                        token.ThrowIfCancellationRequested();
                        if(!cached.Stale)return cached;
                    }
                }
            } catch(Exception e) when(Recoverable(e) && !token.IsCancellationRequested) { }
            try{
                if(url.StartsWith("https://tilecache.rainviewer.com/",StringComparison.Ordinal) ||
                    url.StartsWith("https://api.rainviewer.com/",StringComparison.Ordinal))
                    await WaitRadarTurn(token).ConfigureAwait(false);
                await Network.WaitAsync(token).ConfigureAwait(false);
                byte[] bytes;
                try{
                    using var timer=CancellationTokenSource.CreateLinkedTokenSource(token);
                    timer.CancelAfter(TimeSpan.FromSeconds(seconds));
                    bool forecast=url.StartsWith("https://api.open-meteo.com/v1/forecast?",StringComparison.Ordinal);
                    if(forecast)_cooldown.Check();
#if VERIFY
                    Interlocked.Increment(ref HttpRequests);
#endif
                    using var response=await _client.GetAsync(url,timer.Token).ConfigureAwait(false);
                    if(forecast)_cooldown.Observe(response);
                    response.EnsureSuccessStatusCode();
                    bytes=emptyFeatures && response.StatusCode==HttpStatusCode.NoContent
                        ? """{"type":"FeatureCollection","features":[]}"""u8.ToArray()
                        :await response.Content.ReadAsByteArrayAsync(timer.Token).ConfigureAwait(false);
                    if(bytes.Length is 0 or >Limit)throw new InvalidDataException("数据大小超出范围");
                } finally { Network.Release(); }
                token.ThrowIfCancellationRequested();
                var value=parse(bytes);
                token.ThrowIfCancellationRequested();
                var now=DateTimeOffset.UtcNow;
                var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
                try{
                    Directory.CreateDirectory(_path);
                    await File.WriteAllBytesAsync(tmp,bytes,token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    File.Move(tmp,file,true);
                    TrimCache();
                }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
                finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch(Exception e)when(e is IOException or UnauthorizedAccessException){}}
                token.ThrowIfCancellationRequested();
                return new(value,now,false);
            }catch(Exception e)when(cached!=null && Recoverable(e) && !token.IsCancellationRequested){return cached;}
        }finally{gate.Release();}
    }
    private long _nextCleanup;
    private void TrimCache()
    {
        long now=Environment.TickCount64;
        long next=Interlocked.Read(ref _nextCleanup);
        if(now<next || Interlocked.CompareExchange(ref _nextCleanup,now+1800000,next)!=next)return;
        long total=0;
        foreach(var item in new DirectoryInfo(_path).GetFiles("*.bin").OrderByDescending(f=>f.LastWriteTimeUtc)){
            total+=item.Length;
            if(total>160L*1024*1024 && item.Name.Length==68 && item.Name[..64].All(char.IsAsciiHexDigit))item.Delete();
        }
    }
}

internal sealed class CityBatch : IDisposable
{
    private CancellationTokenSource? _source;
    private long _version;
    private string? _id;
    public (long Version,CancellationToken Token) Start(City city)
    {
        Dispose();
        _id=city.Id; _source=new();
        return (_version,_source.Token);
    }
    public bool Accept(long version,City city)=>version==_version && city.Id==_id && _source is {IsCancellationRequested:false};
    public void Dispose()
    {
        ++_version; _id=null;
        var old=_source; _source=null; old?.Cancel(); old?.Dispose();
    }
}
