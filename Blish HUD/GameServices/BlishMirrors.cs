using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Blish_HUD {
    // Shared source for Blish HUD, Pathing and Timers. A catalog URL identifies
    // an artifact; its host is never used as a download destination.
    internal sealed class BlishMirrors {
        internal const string Seed = "https://cdn.ezgame.cc";
        internal const string Origin = "https://origin.ezgame.cc";
        private static readonly string[] Seeds = { Seed, Origin };
        private const string ListPath = "/packages/blish/mirrors.json";
        internal static BlishMirrors Current = new BlishMirrors(
            new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false },
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                         "EzGame", "Blish", "mirrors.json"));

        private readonly HttpClient _http;
        private readonly string _cache;
        private readonly SemaphoreSlim _refresh = new SemaphoreSlim(1);
        private string[] _bases;
        private DateTime _expires;

        internal BlishMirrors(HttpMessageHandler handler, string cache) {
            _http = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("Blish-HUD/EzGame");
            _cache = cache;
        }

        internal static string[] Parse(string text) {
            var hosts = new List<string>();
            if (!(JObject.Parse(text)["mirrors"] is JArray list)) return hosts.ToArray();
            foreach (var entry in list) {
                if (entry.Type != JTokenType.String) continue;
                string value = entry.Value<string>().TrimEnd('/');
                if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                    !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Query.Length != 0 ||
                    uri.Fragment.Length != 0 || uri.HostNameType != UriHostNameType.Dns ||
                    value.Contains("..") || value.Contains("\\") || value.Any(char.IsWhiteSpace)) continue;
                string host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
                if (host == "ezgame.cc" || host == "pathing.ezgame.cc" || host == "nexus.ezgame.cc") continue;
                string basis = "https://" + host + uri.AbsolutePath.TrimEnd('/');
                if (!hosts.Contains(basis)) hosts.Add(basis);
            }
            return hosts.ToArray();
        }

        private async Task<string[]> Bases(CancellationToken token) {
            await _refresh.WaitAsync(token).ConfigureAwait(false);
            try {
                if (_bases == null) {
                    try { if (_cache != null && File.Exists(_cache)) _bases = Parse(File.ReadAllText(_cache)); }
                    catch (Exception e) when (e is IOException || e is JsonException || e is UnauthorizedAccessException) { }
                    if (_bases == null || _bases.Length == 0) _bases = Seeds;
                }
                if (DateTime.UtcNow < _expires) return _bases;
                var failed = new HashSet<string>();
                foreach (string basis in _bases.Concat(Seeds).Distinct()) {
                    try {
                        string text = Encoding.UTF8.GetString(await Get(basis + ListPath, 2, token).ConfigureAwait(false));
                        var parsed = Parse(text);
                        if (parsed.Length == 0) throw new InvalidDataException("Empty mirror list.");
                        // Don't repeat a failed bootstrap on every request during this refresh interval.
                        _bases = parsed.OrderBy(host => failed.Contains(host)).ToArray();
                        _expires = DateTime.UtcNow.AddMinutes(5);
                        if (_cache != null) {
                            try {
                                Directory.CreateDirectory(Path.GetDirectoryName(_cache));
                                File.WriteAllText(_cache, text);
                            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
                        }
                        return _bases;
                    } catch (Exception e) when (Retryable(e, token)) { failed.Add(basis); }
                }
                _expires = DateTime.UtcNow.AddMinutes(1);
                return _bases;
            } finally { _refresh.Release(); }
        }

        private static bool Retryable(Exception e, CancellationToken token) =>
            !token.IsCancellationRequested && (e is HttpRequestException || e is OperationCanceledException ||
                e is JsonException || e is InvalidDataException || e is IOException);

        private async Task<byte[]> Get(string url, int seconds, CancellationToken token) {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
                using (var response = await _http.GetAsync(url, timeout.Token).ConfigureAwait(false)) {
                    if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException("HTTP " + (int)response.StatusCode);
                    return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                }
            }
        }

        internal async Task<T> Read<T>(string path, Func<byte[], T> parse, CancellationToken token = default, int seconds = 5) {
            Exception last = null;
            foreach (string basis in await Bases(token).ConfigureAwait(false)) {
                token.ThrowIfCancellationRequested();
                try {
                    var bytes = await Get(basis + path, seconds, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return parse(bytes);
                } catch (Exception e) when (Retryable(e, token)) { last = e; }
            }
            throw new HttpRequestException("No Blish mirror could serve " + path, last);
        }

        internal Task<T> Json<T>(string path, CancellationToken token = default) where T : class =>
            Read(path, bytes => JsonConvert.DeserializeObject<T>(Encoding.UTF8.GetString(bytes))
                                   ?? throw new InvalidDataException("Empty JSON."), token);

        internal static string Artifact(string value, string product) {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
                uri.Host != "ezgame.cc" || !uri.IsDefaultPort || uri.UserInfo.Length != 0)
                throw new InvalidDataException("Unexpected artifact URL.");
            string prefix = "/packages/" + product + "/artifacts/";
            string path = Uri.UnescapeDataString(uri.AbsolutePath);
            if (!path.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException("Wrong package.");
            string[] parts = path.Substring(prefix.Length).Split('/');
            if (parts.Length != 2 || parts[0].Length != 64 ||
                parts[0].Any(c => !(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) ||
                string.IsNullOrWhiteSpace(parts[1]) || parts[1] == "." || parts[1] == ".." ||
                parts[1].Contains("\\")) throw new InvalidDataException("Invalid artifact path.");
            return uri.AbsolutePath;
        }

        internal async Task Download(string path, string destination, Action<int> progress = null,
                                     CancellationToken token = default) {
            string temp = destination + "." + Guid.NewGuid().ToString("N") + ".part";
            Exception last = null;
            try {
                foreach (string basis in await Bases(token).ConfigureAwait(false)) {
                    token.ThrowIfCancellationRequested();
                    try {
                        progress?.Invoke(0);
                        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                            timeout.CancelAfter(TimeSpan.FromSeconds(6));
                            using (var response = await _http.GetAsync(basis + path, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false)) {
                                if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException("HTTP " + (int)response.StatusCode);
                                long? size = response.Content.Headers.ContentLength;
                                using (var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                                using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                                using (timeout.Token.Register(input.Dispose)) {
                                    var buffer = new byte[81920];
                                    while (true) {
                                        timeout.CancelAfter(TimeSpan.FromSeconds(15));
                                        int n = await input.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false);
                                        if (n == 0) break;
                                        await output.WriteAsync(buffer, 0, n, timeout.Token).ConfigureAwait(false);
                                        if (size > 0) progress?.Invoke((int)(output.Position * 100 / size.Value));
                                    }
                                    if (size.HasValue && output.Position != size.Value) throw new InvalidDataException("Truncated archive.");
                                }
                            }
                        }
                        using (var stream = File.OpenRead(temp))
                        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                            if (zip.Entries.Count == 0) throw new InvalidDataException("Empty archive.");
                    } catch (Exception e) when (Retryable(e, token) || (e is ObjectDisposedException && !token.IsCancellationRequested)) {
                        last = e;
                        continue;
                    }
                    token.ThrowIfCancellationRequested();
                    if (File.Exists(destination)) File.Replace(temp, destination, null);
                    else File.Move(temp, destination);
                    return;
                }
                throw new HttpRequestException("No Blish mirror could serve " + path, last);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
