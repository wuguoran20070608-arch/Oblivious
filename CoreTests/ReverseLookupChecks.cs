using Oblivious.Core;
using System.Net;

// Feasibility exercise only. This project is not referenced by the Windows client.
// There is no network transport or credential, and no test accepts real positions.
internal static class ReverseLookupChecks
{
    private enum Reply { City, Empty, Denied, Offline, RateLimited, Timeout, Late, Ambiguous, Renamed, Mismatch }
    private sealed record Candidate(string Code,string Name);

    private sealed class SimulatedService(Reply reply)
    {
        public int Calls;
        public readonly TaskCompletionSource<Candidate?> Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<Candidate?> Lookup(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Calls++;
            return reply switch
            {
                Reply.Empty => Task.FromResult<Candidate?>(null),
                Reply.Denied => throw new UnauthorizedAccessException(),
                Reply.Offline => throw new HttpRequestException(),
                Reply.RateLimited => throw new HttpRequestException("throttled",null,HttpStatusCode.TooManyRequests),
                Reply.Timeout => throw new TimeoutException(),
                Reply.Late => Pending.Task, // Deliberately ignores cancellation.
                Reply.Ambiguous => Task.FromResult<Candidate?>(new("", "鼓楼区")),
                Reply.Renamed => Task.FromResult<Candidate?>(new("500234", "开县")),
                Reply.Mismatch => Task.FromResult<Candidate?>(new("440100", "武汉")),
                _ => Task.FromResult<Candidate?>(new("420100", "武汉"))
            };
        }
    }

    private static async Task<AreaMatch> Suggest(AreaMatch local, bool consent,
        SimulatedService service, CancellationToken revoked)
    {
        if (!consent || local.Outcome != LocationOutcome.OutsideCoverage || revoked.IsCancellationRequested)
            return local;
        try
        {
            var result = await service.Lookup(revoked).WaitAsync(revoked);
            if (!revoked.IsCancellationRequested && result != null &&
                PlaceIndex.CityEntry(result.Name) is {} entry && entry.Code == result.Code)
                return new(LocationOutcome.CityChoices,null,[],[entry.City],true);
        }
        catch (Exception e) when (e is OperationCanceledException or HttpRequestException or
            TimeoutException or UnauthorizedAccessException) { }
        return local;
    }

    public static async Task Run(Action<bool,string> check)
    {
        var unsupported = AreaMatch.Failure(LocationOutcome.OutsideCoverage);
        var mock = new SimulatedService(Reply.City);
        check(await Suggest(unsupported,false,mock,default)==unsupported && mock.Calls==0,"no consent, no lookup");
        foreach (var outcome in new[]{LocationOutcome.Denied,LocationOutcome.Invalid,LocationOutcome.Unavailable,
            LocationOutcome.TimedOut,LocationOutcome.UnknownCity,LocationOutcome.IndexUnavailable})
        {
            var state = AreaMatch.Failure(outcome);
            check(await Suggest(state,true,mock,default)==state && mock.Calls==0,"ineligible "+outcome);
        }
        foreach (var match in new[]{PlaceIndex.Locate(30.514,114.414,50),PlaceIndex.Locate(32.041,118.821,35),
            PlaceIndex.Locate(22.55,113.96,46000)})
            check(await Suggest(match,true,mock,default)==match && mock.Calls==0,"local decision takes precedence");
        var suggestion=await Suggest(unsupported,true,mock,default);
        check(suggestion is { Outcome: LocationOutcome.CityChoices, Certain: null, Cities.Length: 1 } &&
            suggestion.Cities[0]==WeatherService.Wuhan && mock.Calls==1,"only a candidate, never auto-commit");
        check(await Suggest(unsupported,false,mock,default)==unsupported && mock.Calls==1,"no persistent consent");
        foreach (var reply in new[]{Reply.Empty,Reply.Denied,Reply.Offline,Reply.RateLimited,Reply.Timeout,
            Reply.Ambiguous,Reply.Renamed,Reply.Mismatch})
        {
            var failure = new SimulatedService(reply);
            check(await Suggest(unsupported,true,failure,default)==unsupported && failure.Calls == 1,
                "return to local manual choice, no loop "+reply);
        }
        using var revoke = new CancellationTokenSource();
        var delayed = new SimulatedService(Reply.Late);
        var current = Suggest(unsupported,true,delayed,revoke.Token);
        check(!current.IsCompleted && delayed.Calls==1, "in flight");
        revoke.Cancel();
        check(await current==unsupported, "withdrawing abandons pending response");
        delayed.Pending.SetResult(new("420100","武汉"));
        check(await current==unsupported && await Suggest(unsupported,true,delayed,revoke.Token)==unsupported &&
            delayed.Calls==1, "late response discarded, no subsequent dispatch");
        Console.WriteLine("R2.4 mock only | no-consent calls 0 | writes after cancellation 0 | external calls 0");
    }
}
