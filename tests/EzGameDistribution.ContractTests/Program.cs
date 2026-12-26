using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Modules;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.IO.Compression;

internal static class Program {

    private static async Task<int> Main() {
        var failures = new List<string>();

        const string sha256 = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

        ExpectEqual("package repository", "/packages/blish/", EzGameDistribution.PackageRepositoryUrl, failures);
        ExpectEqual("spoiled modules", "/packages/blish/spoiled.json", EzGameDistribution.SpoiledModulesUrl, failures);
        ExpectEqual("core versions", "/packages/blish/versions.json?cv={0}", EzGameDistribution.CoreVersionsUrl, failures);
        ExpectEqual("festivals", "/packages/blish/general/getactivefestivals", EzGameDistribution.ActiveFestivalsUrl, failures);
        ExpectEqual("build information", "/packages/blish/general/getbuildinfo", EzGameDistribution.BuildInfoUrl, failures);

        ExpectArtifactUrl($"https://ezgame.cc/packages/blish/artifacts/{sha256}/module.bhm", true, failures);
        ExpectArtifactUrl($"https://EZGAME.CC/packages/blish/artifacts/{sha256}/Blish.HUD.zip?download=1", true, failures);
        ExpectArtifactUrl("https://ezgame.cc/packages/blish/packages.gz", false, failures);
        ExpectArtifactUrl("https://ezgame.cc/packages/blish/artifacts/module.bhm", false, failures);
        ExpectArtifactUrl("https://ezgame.cc/packages/blish/artifacts/", false, failures);
        ExpectArtifactUrl($"https://ezgame.cc/packages/blish/artifacts/{sha256}/nested/module.bhm", false, failures);
        ExpectArtifactUrl($"https://ezgame.cc/packages/blish/artifacts/{sha256}%2Fother/module.bhm", false, failures);
        ExpectArtifactUrl($"https://ezgame.cc/packages/blish/artifacts/{sha256}/%2e%2e", false, failures);
        ExpectArtifactUrl("https://ezgame.cc/packages/blish/artifacts/not-a-sha256/module.bhm", false, failures);
        ExpectArtifactUrl($"https://ezgame.cc/packages/pathing/artifacts/{sha256}/module.bhm", false, failures);
        ExpectArtifactUrl($"https://blish.ezgame.cc/artifacts/{sha256}/module.bhm", false, failures);
        ExpectArtifactUrl($"https://ezgame.cc.evil.example/packages/blish/artifacts/{sha256}/module.bhm", false, failures);
        ExpectArtifactUrl($"http://ezgame.cc/packages/blish/artifacts/{sha256}/module.bhm", false, failures);
        ExpectArtifactUrl($"https://ezgame.cc:8443/packages/blish/artifacts/{sha256}/module.bhm", false, failures);
        ExpectArtifactUrl("not a URL", false, failures);

        await CheckBootstrap();
        await CheckMirrors();
        await CheckSpoiledModuleCache(failures);

        if (failures.Count == 0) {
            Console.WriteLine("EzGame distribution endpoint contract tests passed.");
            return 0;
        }

        foreach (string failure in failures) Console.Error.WriteLine(failure);
        return 1;
    }

    private static async Task CheckBootstrap() {
        const string cdn = "https://cdn.ezgame.cc";
        const string origin = "https://origin.ezgame.cc";
        const string path = "/packages/pathing/repo.json";
        foreach (bool listAvailable in new[] { true, false }) {
            var http = new MirrorTestHandler();
            http.IndexResponse = url => listAvailable && url.Host == "origin.ezgame.cc"
                ? MirrorTestHandler.Reply("""{"mirrors":["https://cdn.ezgame.cc","https://origin.ezgame.cc"]}""")
                : MirrorTestHandler.Reply("offline", 503);
            http.Respond = (url, token) => url.Host == "origin.ezgame.cc"
                ? MirrorTestHandler.Reply("[]") : MirrorTestHandler.Reply("offline", 503);
            await BlishMirrors.Current.Json<string[]>(path);
            var expected = new List<string> { cdn + MirrorTestHandler.Index, origin + MirrorTestHandler.Index };
            if (!listAvailable) expected.Add(cdn + path);
            expected.Add(origin + path);
            if (!http.Calls.SequenceEqual(expected)) throw new Exception("Cold start must survive an unreachable CDN.");
        }
    }

    private static async Task CheckMirrors() {
        var dir = Directory.CreateTempSubdirectory("blish-mirrors-");
        try {
            string cache = Path.Combine(dir.FullName, "mirrors.json");
            var http = new MirrorTestHandler(cache);
            http.Manifest = """{"mirrors":["https://ezgame.cc","https://EZGAME.CC./proxy","http://wrong.test","https://a.test/hud/","https://a.test/hud","https://b.test"]}""";
            const string hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
            var path = BlishMirrors.Artifact("https://ezgame.cc/packages/pathing/artifacts/" + hash + "/demo.taco", "pathing");
            var destination = Path.Combine(dir.FullName, "demo.taco");
            var archive = new MemoryStream();
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, true)) zip.CreateEntry("example.xml");
            var bytes = archive.ToArray();
            http.Respond = (url, ct) => url.Host == "a.test" ? MirrorTestHandler.Reply("not a ZIP") :
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
            await BlishMirrors.Current.Download(path, destination);
            if (!http.Calls.SequenceEqual(new[] { BlishMirrors.Seed + MirrorTestHandler.Index, "https://a.test/hud" + path, "https://b.test" + path })
                || !File.ReadAllBytes(destination).SequenceEqual(bytes)) throw new Exception("Mirror sequence or archive invalid.");
            http = new MirrorTestHandler(cache) { Manifest = "invalid" };
            http.Respond = (url, ct) => MirrorTestHandler.Reply("", url.Host == "a.test" ? 302 : 404);
            try {
                await BlishMirrors.Current.Download(path, destination);
                throw new Exception("Unexpected success.");
            } catch (HttpRequestException) { }
            if (!http.Calls.TakeLast(2).SequenceEqual(new[] { "https://a.test/hud" + path, "https://b.test" + path }) ||
                !File.ReadAllBytes(destination).SequenceEqual(bytes) || Directory.EnumerateFiles(dir.FullName, "*.part").Any())
                throw new Exception("Lost last good index, damaged old pack or leaked partial file.");
            var timerPath = BlishMirrors.Artifact("https://ezgame.cc/packages/timers/artifacts/" + hash + "/Hero-Timers-EzGame.zip", "timers");
            http.Respond = (url, ct) => {
                var content = new ByteArrayContent(bytes);
                if (url.Host == "a.test") content.Headers.ContentLength = bytes.Length + 100;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
            };
            await BlishMirrors.Current.Download(timerPath, destination);
            if (http.Calls.Last() != "https://b.test" + timerPath) throw new Exception("Truncated transfer did not fail over.");
        } finally { dir.Delete(true); }
    }

    private static async Task CheckSpoiledModuleCache(ICollection<string> failures) {
        var directory = Directory.CreateTempSubdirectory("blish-spoiled-tests-");
        string path = Path.Combine(directory.FullName, "spoiled.json");
        try {
            File.WriteAllText(path, "[\"cached.module_1.0.0\"]");
            var list = new SpoiledModuleList(path);
            list.LoadCached();
            var http = new MirrorTestHandler();
            var entered = new TaskCompletionSource<bool>();
            var release = new TaskCompletionSource<bool>();
            http.Respond = async (url, token) => {
                entered.TrySetResult(true);
                await release.Task;
                return await MirrorTestHandler.Reply("[\"fresh.module_2.0.0\"]");
            };
            var refresh = list.RefreshAsync(CancellationToken.None);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (refresh.IsCompleted || !list.Contains("cached.module_1.0.0")) failures.Add("Refresh lost existing data.");
            release.SetResult(true);
            await refresh;
            if (http.Calls.Last() != "https://a.test/hud" + EzGameDistribution.SpoiledModulesUrl) failures.Add("Wrong mirror.");
            foreach (bool timeout in new[] { true, false }) {
                http.Respond = (url, ct) => timeout ? throw new TaskCanceledException() : MirrorTestHandler.Reply("[1]");
                await list.RefreshAsync(CancellationToken.None);
                var restored = new SpoiledModuleList(path);
                restored.LoadCached();
                if (!list.Contains("fresh.module_2.0.0") || !restored.Contains("fresh.module_2.0.0") || list.Contains("cached.module_1.0.0"))
                    failures.Add("Timeout or invalid data replaced the last valid list.");
            }
            using var cancellation = new CancellationTokenSource();
            int count = http.Calls.Count;
            http.Respond = async (url, ct) => {
                cancellation.Cancel();
                await Task.Delay(Timeout.Infinite, ct);
                return null;
            };
            await list.RefreshAsync(cancellation.Token).WaitAsync(TimeSpan.FromSeconds(5));
            if (http.Calls.Count != count + 1 || !list.Contains("fresh.module_2.0.0")) failures.Add("Cancellation triggered another request.");
            File.WriteAllText(path, "invalid JSON");
            new SpoiledModuleList(path).LoadCached();
            var empty = new SpoiledModuleList(Path.Combine(directory.FullName, "missing.json"));
            empty.LoadCached();
            if (empty.Contains("fresh.module_2.0.0")) failures.Add("Missing file should produce empty list.");
        } finally { directory.Delete(true); }
    }

    private static void ExpectEqual(string name, string expected, string actual, ICollection<string> failures) {
        if (!string.Equals(expected, actual, StringComparison.Ordinal)) {
            failures.Add($"{name}: expected '{expected}', got '{actual}'.");
        }
    }

    private static void ExpectArtifactUrl(string value, bool expected, ICollection<string> failures) {
        bool actual = EzGameDistribution.IsArtifactUrl(value);
        if (actual != expected) failures.Add($"artifact URL '{value}': expected {expected}, got {actual}.");
    }

}

namespace Blish_HUD {
    internal sealed class Logger {
        public static Logger GetLogger<T>() => new Logger();
        public void Warn(Exception exception, string message) { }
    }
}
