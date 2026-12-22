#if VERIFY
using Oblivious.Core;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Oblivious;

public sealed partial class MainWindow
{
    // Replay a successful QA session without making a second provider request.
    // The real parser, cache writes, cancellation and error paths remain in use.
    private RecordedWeather? _recordedWeather;
    private sealed class RecordedWeather : HttpMessageHandler
    {
        internal int ForecastCount, UnknownLocationCount;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            // Always yield so overlapping city switches can cancel the earlier request.
            await Task.Delay(80, token).ConfigureAwait(false);
            var url = request.RequestUri!.OriginalString;
            var city = Regex.Match(url, @"^https://api\.open-meteo\.com/v1/forecast\?latitude=(-?[0-9]{1,2}\.[0-9]{5})&longitude=(-?[0-9]{1,3}\.[0-9]{5})&current=");
            if (city.Success)
            {
                Interlocked.Increment(ref ForecastCount);
                var key = city.Groups[1].Value + "_" + city.Groups[2].Value;
                // A normal city request doesn't need the district file. Preserve that
                // startup order while still checking every replayed forecast key.
                if (!WeatherService.Popular.Any(c => c.Key == key) &&
                    !PlaceIndex.All.Any(e => e.City.Key == key))
                    Interlocked.Increment(ref UnknownLocationCount);
            }
            var recorded = Path.Combine(Probe.Dir,"Responses");
            var file = city.Success
                ? Path.Combine(recorded, $"forecast-v2-{city.Groups[1].Value}_{city.Groups[2].Value}.json")
                : Path.Combine(recorded, "Weather34", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("v1|" + url))) + ".bin");
            if (!File.Exists(file)) return new HttpResponseMessage(HttpStatusCode.NotFound);
            var bytes = await File.ReadAllBytesAsync(file,token).ConfigureAwait(false);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }
    }

    // Both services must use the same transport before any viewport work is queued.
    // An expired secondary cache must never turn an offline run into a live request.
    private bool TryUseIsolatedWeather()
    {
        bool replay = Environment.GetEnvironmentVariable("OB_REPLAY") == "1";
        bool offline = Environment.GetEnvironmentVariable("OB_OFFLINE") == "1";
        if (!replay && !offline) return false;
        if (replay && offline) throw new InvalidOperationException("Choose either local replay or offline cache.");
        HttpMessageHandler handler = replay ? (_recordedWeather = new RecordedWeather()) : new OfflineLink();
        var http = new HttpClient(handler);
        Closed += (_, _) => http.Dispose();
        _vm.Data = new WeatherService(Path.Combine(Probe.Dir,"Cache"),http);
        _feeds = new Feeds(_vm.Storage,http,_vm.Data.Cooldown);
        Probe.Write(replay ? "REPLAY QA provider responses from local files" : "OFFLINE QA forecast and secondary transports disabled");
        return true;
    }
}
#endif
