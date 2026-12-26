using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Blish_HUD.Licensing;

internal static class Program {
    private static void Main() {
        var http = new MirrorTestHandler();
        var serverTime = new DateTime(2026, 12, 31, 16, 0, 0, DateTimeKind.Utc);
        http.Respond = (url, token) => url.Host == "a.test" ? MirrorTestHandler.Reply("offline", 503)
            : MirrorTestHandler.Reply("{\"utcNow\":\"2027-01-01T00:00:00+08:00\"}");
        if (EzGameTimeClient.GetUtcNow() != serverTime || http.Calls.Count != 3 || http.Calls[2] != "https://b.test/api/blish/time")
            throw new Exception("Server time must take precedence, including at expiry.");
        http.Respond = (url, token) => url.Host == "a.test" ? MirrorTestHandler.Reply("{}")
            : MirrorTestHandler.Reply("{\"utcNow\":\"2026-12-31T16:00:00Z\"}");
        if (EzGameTimeClient.GetUtcNow() != serverTime) throw new Exception("Incomplete time must try next mirror.");
        foreach (var body in new[] { "invalid", "{}", "{\"utcNow\":\"bad\"}" }) {
            http.Respond = (url, token) => MirrorTestHandler.Reply(body);
            CheckLocalTime();
        }
        http.Respond = (url, token) => MirrorTestHandler.Reply("offline", 503);
        CheckLocalTime();
        var release = new TaskCompletionSource<bool>();
        http.Respond = async (url, token) => { await release.Task; return await MirrorTestHandler.Reply("{}"); };
        var stopwatch = Stopwatch.StartNew();
        try {
            CheckLocalTime();
            if (stopwatch.Elapsed.TotalSeconds < 2.8 || stopwatch.Elapsed.TotalSeconds > 4.5)
                throw new Exception("A hanging request must stop delaying startup after 3 seconds.");
        } finally { release.SetResult(true); }
        Console.WriteLine("PASS: mirror time, failover, offline and invalid responses, three-second startup limit.");
    }

    private static void CheckLocalTime() {
        DateTime before = DateTime.UtcNow;
        DateTime result = EzGameTimeClient.GetUtcNow();
        if (result.Kind != DateTimeKind.Utc || result < before || result > DateTime.UtcNow.AddSeconds(1))
            throw new Exception("Failed time requests must use the computer's current UTC time.");
    }
}
