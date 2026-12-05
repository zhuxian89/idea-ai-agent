using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using LocalAIAgentClient;

internal static class DesktopChecks
{
    internal static async Task Run(string root, Action<bool, string> check)
    {
        const string secret = "private-test-credential";
        var log = Path.Combine(root, "client.log");
        File.WriteAllText(log, new string('x', 512 * 1024));
        ClientLog.Write(root, "测试", new IOException("ide_token=" + secret, new Exception("Cookie: " + secret)));
        var entry = File.ReadAllText(log);
        check(entry.Contains("测试") && entry.Contains("System.IO.IOException") && !entry.Contains(secret), "diagnostic fields exclude credentials");
        check(new FileInfo(log + ".1").Length == 512 * 1024 && new FileInfo(log).Length < 1024, "bounded previous log");

        var state = Path.Combine(root, "relay-tabs.json");
        check(ClientState.Read<SavedTab[]>(state) == null, "first remote session");
        var tabs = new[] { new SavedTab { account = "a", node = "same", active = true }, new SavedTab { account = "b", node = "same" } };
        ClientState.Save(state, tabs);
        var restored = ClientState.Read<SavedTab[]>(state);
        check(restored.Select(t => t.account).SequenceEqual(new[] { "a", "b" }) && restored.All(t => t.node == "same"), "tab order and account namespace");
        check(restored[0].active && !restored[1].active, "active tab independent of tab strip order");
        check(Routes.Node(restored[1].Address()) == "same", "saved tab addresses use Relay node routes");
        check(new SavedTab { account = "a", node = ".." }.Address() == null && new SavedTab().Address() == null, "invalid saved routes skipped");
        ClientState.Save(state, tabs.Take(1).ToArray());
        check(ClientState.Read<SavedTab[]>(state).Length == 1, "closed tab removed from next session");
        File.WriteAllText(state, "{");
        check(ClientState.Read<SavedTab[]>(state) == null, "damaged preferences open picker");
        await ShellWindow.VerifyRemote(root, check);

        var windowFile = Path.Combine(root, "window.json");
        WindowPlacement Placement(int left, int top, int right, int bottom) {
            File.WriteAllText(windowFile, JsonSerializer.Serialize(new { left, top, right, bottom, maximized = true }));
            return ClientState.Read<WindowPlacement>(windowFile);
        }
        var primary = new Rectangle(0, 0, 1920, 1080);
        var secondary = new Rectangle(-1920, -160, 1920, 1080);
        var secondaryWork = new Rectangle(-1880, -120, 1880, 1040);
        var offPrimary = Placement(-1800, -160, -900, 460);
        check(offPrimary.CaptionReachable(secondary, secondaryWork) && !offPrimary.CaptionReachable(primary, primary),
            "negative-coordinate monitor with taskbar, and fallback when the monitor is removed");
        check(Placement(-800, -31, 96, 600).CaptionReachable(primary, primary) &&
            !Placement(-800, -31, 95, 600).CaptionReachable(primary, primary), "reachable caption width boundary");
        check(!Placement(10, -32, 520, 400).CaptionReachable(primary, primary) &&
            !Placement(10, 1080, 520, 1600).CaptionReachable(primary, primary), "caption outside vertical work area");
        check(!Placement(100, 100, 50, 600).CaptionReachable(primary, primary) &&
            !Placement(0, int.MaxValue, 520, int.MaxValue).CaptionReachable(primary, primary), "invalid saved bounds");
        ClientState.Save(windowFile, offPrimary);
        var originalWindow = File.ReadAllText(windowFile);
        using var placementJson = JsonDocument.Parse(originalWindow);
        check(placementJson.RootElement.GetProperty("maximized").GetBoolean() &&
            ClientState.Read<WindowPlacement>(windowFile).CaptionReachable(secondary, secondaryWork),
            "previous window.json fields round-trip with maximized state");
        Directory.CreateDirectory(windowFile + ".new");
        ClientState.Save(windowFile, offPrimary);
        ClientState.Save(state, tabs);
        check(File.ReadAllText(windowFile) == originalWindow && File.ReadAllText(log).Contains("保存 window.json") &&
            ClientState.Read<SavedTab[]>(state).Length == 2, "failed placement write retains original, logs filename and allows tab save");

        using (var probe = new BackendProbe())
        using (var listener = new TcpListener(IPAddress.Loopback, 0)) {
            listener.Start();
            var host = new Host { url = "http://" + listener.LocalEndpoint };
            async Task Serve(string status) {
                using var connection = await listener.AcceptTcpClientAsync();
                using var stream = connection.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
                while (await reader.ReadLineAsync() is string line && line.Length > 0) { }
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));
            }
            var reply = Serve("200 OK");
            check(!await probe.Running(host), "unrelated HTTP server is not a running backend");
            await reply;
            try {
                await probe.WaitForStart(() => null, TimeSpan.FromMilliseconds(60), CancellationToken.None);
                check(false, "missing descriptor must time out");
            } catch (TimeoutException) { check(true, "start deadline with no file event"); }
            int reads = 0;
            reply = Serve("401 Unauthorized");
            await probe.WaitForStart(() => ++reads == 1 ? null : host, TimeSpan.FromSeconds(4), CancellationToken.None);
            await reply;
            check(reads == 2, "retry discovers backend when descriptor appears late");
            reply = Serve("503 Service Unavailable");
            check(!await probe.Running(host), "unavailable backend on the same address reports stopped");
            await reply;
            reply = Serve("401 Unauthorized");
            check(await probe.Running(host), "backend recovery is detected with the unchanged descriptor");
            await reply;
            listener.Stop();
            check(!await probe.Running(host), "backend disappears while descriptor remains");
        }

        object Release(string tag, string version, bool draft = false, string state = "uploaded") =>
            new { tag_name = tag, draft, prerelease = true, assets = new[] { new { name = $"LocalAIAgentClient-{version}-windows-x64-setup.exe", state } } };
        var first = Enumerable.Repeat(Release("v99.0.0", "99.0.0"), 100).ToArray();
        var last = new[] { Release("standalone-v99.0.0", "99.0.0"), Release("windows-client-v0.10.2", "0.10.2"),
            Release("windows-client-v2.0.0", "2.0.0", draft: true), Release("windows-client-v3.0.0", "1.0.0"),
            Release("windows-client-v4.0.0", "4.0.0", state: "starter"), Release("windows-client-v0.9.9", "0.9.9") };
        using (var http = new HttpClient(new Releases(first, last))) {
            var result = await ClientUpdates.FindAsync(http, new Version(0, 9, 8));
            check(result == new Version(0, 10, 2), "newest public Windows installer across pages, including trials");
            check(ClientUpdates.ReleasePage(result).AbsoluteUri == "https://github.com/zhuxian89/local-ai-agent/releases/tag/windows-client-v0.10.2", "official download page");
            check(await ClientUpdates.FindAsync(http, result) == null, "installed version is current");
        }
    }

    private sealed class Releases(object[] first, object[] last) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var data = request.RequestUri.Query switch {
                "?per_page=100&page=1" => first, "?per_page=100&page=2" => last,
                _ => throw new InvalidDataException("Unexpected release page")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(data)) });
        }
    }
}
