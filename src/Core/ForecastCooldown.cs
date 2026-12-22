using System.Net;
using System.Net.Http;

namespace Oblivious.Core;

// One window shares the /forecast quota between the current city and the
// regional grid. Never delay the UI or throttle unrelated providers.
internal sealed class ForecastCooldown(TimeProvider clock)
{
    private readonly object _gate = new();
    private DateTimeOffset _until;

    internal DateTimeOffset? RetryAt
    {
        get { lock (_gate) return _until > clock.GetUtcNow() ? _until : null; }
    }

    internal void Check()
    {
        if (RetryAt != null)
            throw new HttpRequestException("天气服务已要求稍后重试。", null, HttpStatusCode.TooManyRequests);
    }

    internal void Observe(HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.TooManyRequests ||
            response.Headers.RetryAfter is not { } retry) return;
        var now = clock.GetUtcNow();
        var next = retry.Date;
        if (retry.Delta is { } delay && delay <= DateTimeOffset.MaxValue - now) next = now + delay;
        if (next is not { } until || until <= now) return;
        // Simultaneous regional requests can finish in either order.
        lock (_gate) if (until > _until) _until = until;
    }
}
