using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using LocalAIAgentClient;

using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contract.json")));
var root = doc.RootElement;
int count = 0;
void Equal<T>(T actual, T expected, string name)
{
    if (!Equals(actual, expected)) throw new Exception($"{name}: expected {expected}, got {actual}");
    count++;
}
var origin = Routes.Loopback("http://127.0.0.1:7001");
foreach (var row in root.GetProperty("loopback").EnumerateArray())
    Equal(Routes.Loopback(row[0].GetString()) != null, row[1].GetBoolean(), row[0].GetString());
foreach (var row in root.GetProperty("tokens").EnumerateArray())
    Equal(Routes.SignIn(origin, row[0].GetString()).Query, "?ide_token=" + row[1].GetString(), "sign-in");
foreach (var row in root.GetProperty("links").EnumerateArray())
    Equal(Routes.DeepLink(row[0].GetString())?.AbsoluteUri, row[1].GetString(), row[0].GetString());
foreach (var row in root.GetProperty("external").EnumerateArray())
    Equal(Routes.External(new Uri(row[0].GetString())), row[1].GetBoolean(), row[0].GetString());
foreach (var row in root.GetProperty("navigation").EnumerateArray()) {
    var action = Routes.Navigation(new Uri(row[1].GetString()), Routes.Relay, row[0].GetString(), false, true);
    Equal(action, Enum.Parse<NavigationAction>(row[2].GetString(), true), row[1].GetString());
}
Equal(Routes.Navigation(new Uri("https://example.org"), Routes.Relay, null, false, false), NavigationAction.Cancel, "unsolicited external navigation");
Equal(Routes.Navigation(new Uri(origin, "/n/a/"), origin, null, true, true), NavigationAction.Allow, "local page");
var restore = root.GetProperty("restore");
Equal(Routes.Restore(new Uri("http://127.0.0.1:7002"), new Uri(restore[0].GetString())).AbsoluteUri, restore[1].GetString(), "restore");
var renewal = new Renewal();
foreach (var row in root.GetProperty("renew").EnumerateArray()) Equal(renewal.TryAgain(), row.GetBoolean(), "retry");
renewal.Completed(); Equal(renewal.TryAgain(), true, "next request");
var profiles = new HashSet<string>();
foreach (var account in new[] { "a", "b" })
    for (int i = 0; i < 5; i++) Equal(profiles.Add(Routes.Profile(account, i.ToString())), true, "profile");
Equal(Routes.Profile("a", "1"), Routes.Profile("a", "1"), "stable profile");
Equal(Routes.Filename(@"..\nest/CON.txt. "), "_CON.txt", "reserved filename");
Equal(Routes.Filename("..."), "download", "empty filename");
Equal(PageSuspension.Eligible(true, false, false, false, 0), true, "node page suspends");
Equal(PageSuspension.Eligible(false, true, false, false, 0), true, "local page suspends");
Equal(PageSuspension.Eligible(false, false, false, false, 0), false, "picker page stays running");
Equal(PageSuspension.Eligible(true, false, true, false, 0), false, "popup stays running");
Equal(PageSuspension.Eligible(true, false, false, true, 0), false, "disposed page is skipped");
Equal(PageSuspension.Eligible(false, true, false, false, 1), false, "active download blocks suspend");

var nav = new LocalNavigation();
var attachment = new Uri(origin, "/p/demo/api/file?raw=1&download=1&path=a.txt");
nav.Begin(1, attachment);
Equal(nav.Response(1, 401, false, false), LocalResponse.Retry, "attachment 401");
nav.Begin(2, Routes.SignIn(origin, "new"));
Equal(nav.Response(2, 200, true, false), LocalResponse.Document, "sign-in document");
nav.Begin(3, attachment);
Equal(nav.Response(3, 401, false, false), LocalResponse.Unauthorized, "same attachment refused after sign-in");
nav.Renewal.Completed();
nav.Begin(4, attachment);
Equal(nav.Response(4, 200, false, true), LocalResponse.Interrupted, "download announced after abort");
Equal(nav.ConfirmDownload(new Uri(origin, "/other")), false, "unrelated download");
Equal(nav.ConfirmDownload(attachment), true, "download matches request");
nav.Begin(5, attachment);
Equal(nav.ConfirmDownload(attachment), true, "download announced before abort");
Equal(nav.Response(5, 200, false, true), LocalResponse.Ignore, "confirmed download");
Equal(nav.Response(5, 500, false, true), LocalResponse.Failed, "HTTP error on attachment");
nav.Begin(6, origin);
Equal(nav.Response(5, 200, false, true), LocalResponse.Ignore, "older navigation");
Equal(nav.Response(6, 0, false, true), LocalResponse.Failed, "ordinary network failure");
Equal(nav.Response(6, 403, false, false), LocalResponse.Failed, "forbidden page");

var dir = Directory.CreateTempSubdirectory();
try {
    var defaultPrefix = Path.Combine(dir.FullName, "default");
    var discovery = new LocalDiscovery(dir.FullName, defaultPrefix);
    string hostFile = Path.Combine(dir.FullName, "host.json");
    const string valid = """{"protocol":1,"mode":"standalone","url":"http://127.0.0.1:7001","token":"test"}""";
    foreach (string invalid in new[] { valid.Replace("\"standalone\"", "\"plugin\""), valid.Replace("\"mode\":\"standalone\",", ""), valid[..20], valid[..^1], valid.Replace(":1,", ":\"bad\","), "{", "null" }) {
        File.WriteAllText(hostFile, invalid);
        Equal(discovery.Read(), null, "invalid host: " + invalid);
    }
    File.WriteAllText(hostFile + ".new", valid);
    File.Move(hostFile + ".new", hostFile, true);
    Equal(discovery.Read().Origin, origin, "atomic replacement with valid host");
    string record = Path.Combine(dir.FullName, "installation.json");
    string exe = Path.Combine(dir.FullName, "local-ai-agent.exe");
    File.WriteAllText(exe, "");
    File.WriteAllText(record, JsonSerializer.Serialize(new { executable = exe }));
    Equal(discovery.Executable(), exe, "recorded install");
    var isolated = new LocalDiscovery(dir.FullName, defaultPrefix, Path.Combine(dir.FullName, "isolated"));
    Equal(isolated.Executable(), null, "override ignores unrelated install record");
    File.Delete(exe);
    Equal(discovery.Executable(), null, "missing recorded executable");
    File.WriteAllText(record, "{");
    Equal(discovery.Executable(), null, "truncated install record");
    Directory.CreateDirectory(defaultPrefix);
    var fallback = Path.Combine(defaultPrefix, "local-ai-agent.exe");
    File.WriteAllText(fallback, "");
    Equal(discovery.Executable(), fallback, "default install with invalid record");
    Equal(isolated.Executable(), null, "override ignores normal prefix");
    Directory.CreateDirectory(Path.Combine(dir.FullName, "isolated"));
    string isolatedExe = Path.Combine(dir.FullName, "isolated", "local-ai-agent.exe");
    File.WriteAllText(isolatedExe, "");
    Equal(isolated.Executable(), isolatedExe, "override detects isolated install");
    await DesktopChecks.Run(dir.FullName, (ok, name) => Equal(ok, true, name));
} finally { dir.Delete(true); }
Console.WriteLine($"{count} assertions passed.");
