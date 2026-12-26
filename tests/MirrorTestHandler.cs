using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Blish_HUD;

internal sealed class MirrorTestHandler : HttpMessageHandler {
    public const string Index = "/packages/blish/mirrors.json";
    public readonly List<string> Calls = new List<string>();
    public string Manifest = "{\"mirrors\":[\"https://a.test/hud/\",\"https://b.test\"]}";
    public Func<Uri, Task<HttpResponseMessage>> IndexResponse { get; set; }
    public Func<Uri, CancellationToken, Task<HttpResponseMessage>> Respond;

    public MirrorTestHandler(string cache = null) {
        BlishMirrors.Current = new BlishMirrors(this, cache);
    }

    public static Task<HttpResponseMessage> Reply(string body, int status = 200) =>
        Task.FromResult(new HttpResponseMessage((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8) });

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) {
        Uri url = request.RequestUri;
        if (url.Host == "ezgame.cc" || url.Scheme != "https") throw new Exception("Origin contact: " + url);
        Calls.Add(url.AbsoluteUri);
        if (url.AbsolutePath.EndsWith(Index, StringComparison.Ordinal)) return IndexResponse?.Invoke(url) ?? Reply(Manifest);
        return Respond(url, token);
    }
}
