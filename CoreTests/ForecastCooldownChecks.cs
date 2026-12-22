using System.Net;
using System.Net.Http.Headers;
using Oblivious.Core;

internal static partial class UpdateChecks
{
    private sealed class ForecastClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026,12,21,12,0,0,TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class QuotaResponse : HttpMessageHandler
    {
        public int Calls;
        public bool Throttle;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            ++Calls;
            if(!Throttle)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("test")});
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromHours(2));
            return Task.FromResult(response);
        }
    }

    private static async Task CheckCooldown(Action<bool,string> check,City city)
    {
        var clock = new ForecastClock();
        var limit = new ForecastCooldown(clock);
        using var reply = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        limit.Observe(reply);
        check(limit.RetryAt==null,"429 without Retry-After cannot infer a deadline");
        reply.Headers.RetryAfter=new RetryConditionHeaderValue(clock.Now.AddMinutes(-1));
        limit.Observe(reply);
        check(limit.RetryAt==null,"ignore expired deadline");
        reply.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromSeconds(80));
        limit.Observe(reply);
        check(limit.RetryAt==clock.Now.AddSeconds(80),"relative retry deadline");
        reply.Headers.RetryAfter=new RetryConditionHeaderValue(clock.Now.AddMinutes(2));
        limit.Observe(reply);
        reply.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
        limit.Observe(reply);
        check(limit.RetryAt==clock.Now.AddMinutes(2),"late reply cannot shorten the later absolute deadline");
        clock.Now=clock.Now.AddMinutes(2);
        limit.Check();
        check(limit.RetryAt==null,"retry at the advertised instant");
        reply.StatusCode=HttpStatusCode.OK;
        limit.Observe(reply);
        check(limit.RetryAt==null,"ignore headers on successful requests");

        var dir=Path.Combine(AppContext.BaseDirectory,"checks",Guid.NewGuid().ToString("N"));
        var handler=new QuotaResponse();
        using var client=new HttpClient(handler);
        var weather=new WeatherService(dir,client);
        var map=new Feeds(dir,client,weather.Cooldown);
        const string grid="https://api.open-meteo.com/v1/forecast?latitude=1,2&longitude=3,4";
        Task<FeedResult<string>> Load(string query)=>map.ReadAsync(query,TimeSpan.FromTicks(-1),
            TimeSpan.FromHours(1),System.Text.Encoding.UTF8.GetString,default);
        check(!(await Load(grid)).Stale && handler.Calls==1,"regional cache primed");
        handler.Throttle=true;
        try { await weather.GetAsync(city); check(false,"missing throttle"); }
        catch(HttpRequestException e){check(e.InnerException is HttpRequestException {StatusCode:HttpStatusCode.TooManyRequests} &&
            weather.Cooldown.RetryAt!=null && handler.Calls==2,"primary forecast honors server deadline");}
        handler.Throttle=false;
        check((await Load(grid)).Stale && handler.Calls==2,"regional grid uses existing data while paused");
        try { await Load(grid+"&extra=1");check(false,"uncached grid"); }
        catch(HttpRequestException e){check(e.StatusCode==HttpStatusCode.TooManyRequests && handler.Calls==2,"uncached grid stays offline");}
        try { await weather.GetAsync(city,new CancellationToken(true));check(false,"missing cancellation"); }
        catch(OperationCanceledException){check(handler.Calls==2,"cancellation has priority");}
        var air=await Load("https://air-quality-api.open-meteo.com/v1/air-quality?test=1");
        check(!air.Stale && handler.Calls==3,"independent endpoint remains available");
        var other=new WeatherService(dir,client);
        check(other.Cooldown.RetryAt==null,"no process-global or persisted quota state");
        var otherMap=new Feeds(dir,client,other.Cooldown);
        handler.Throttle=true;
        try { await otherMap.ReadAsync(grid+"&extra=2",TimeSpan.Zero,TimeSpan.Zero,
            System.Text.Encoding.UTF8.GetString,default); check(false,"missing map limit"); }
        catch(HttpRequestException){check(other.Cooldown.RetryAt!=null && handler.Calls==4,"regional 429 recorded");}
        try { await other.GetAsync(city);check(false,"missing primary limit"); }
        catch(HttpRequestException){check(handler.Calls==4,"regional 429 prevents redundant primary request");}
    }
}
