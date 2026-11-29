using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LocalAIAgentClient
{
    internal enum NavigationAction { Allow, Cancel, External, RouteNode }

    internal static class Routes
    {
        internal static readonly Uri Relay = new Uri("https://relay.20260310.best/");
        internal static bool SameOrigin(Uri a, Uri b) => a != null && b != null && a.IsAbsoluteUri &&
            a.Scheme == b.Scheme && a.IdnHost == b.IdnHost && a.Port == b.Port && a.UserInfo.Length == 0;

        internal static Uri Loopback(string raw)
        {
            var match = Regex.Match(raw ?? "", @"^http://(\[[0-9A-Fa-f:.]+\]|[0-9.]+):([0-9]+)/?\z");
            if (!match.Success || !int.TryParse(match.Groups[2].Value, out var port) || port < 1 || port > 65535) return null;
            var host = match.Groups[1].Value.Trim('[', ']');
            if (!IPAddress.TryParse(host, out var ip)) return null;
            if (ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() != host) return null;
            var checkedIP = ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
            if (!IPAddress.IsLoopback(checkedIP)) return null;
            return new UriBuilder("http", ip.ToString(), port).Uri;
        }

        internal static Uri SignIn(Uri origin, string token) =>
            new UriBuilder(origin) { Query = "ide_token=" + Uri.EscapeDataString(token) }.Uri;

        internal static Uri Restore(Uri origin, Uri previous) =>
            new Uri(origin.GetLeftPart(UriPartial.Authority) + (previous?.PathAndQuery ?? "/") + previous?.Fragment);

        internal static Uri DeepLink(string raw)
        {
            if (raw == null || Encoding.UTF8.GetByteCount(raw) > 16384) return null;
            var match = Regex.Match(raw, @"^localaiagent://open\?(path|url)=([^&#]+)\z", RegexOptions.IgnoreCase);
            if (!match.Success) return null;
            var value = Uri.UnescapeDataString(match.Groups[2].Value);
            if (value.Contains("\\") || value.Any(char.IsControl)) return null;
            Uri target;
            if (match.Groups[1].Value == "path") {
                if (!value.StartsWith("/") || value.StartsWith("//")) return null;
                target = new Uri(Relay, value);
            } else if (match.Groups[1].Value != "url" || !Uri.TryCreate(value, UriKind.Absolute, out target)) return null;
            return SameOrigin(target, Relay) ? target : null;
        }

        internal static bool External(Uri url) => url != null && (url.Scheme == "mailto" || url.Scheme == "tel" ||
            ((url.Scheme == "https" || url.Scheme == "http") && url.UserInfo.Length == 0 && url.Host.Length > 0));

        internal static string Node(Uri url) => SameOrigin(url, Relay) && url.Segments.Length >= 3 && url.Segments[1] == "n/"
            ? Uri.UnescapeDataString(url.Segments[2].TrimEnd('/')) : null;

        internal static NavigationAction Navigation(Uri url, Uri origin, string node, bool local, bool userInitiated)
        {
            if (SameOrigin(url, origin))
                return !local && Node(url) != node ? NavigationAction.RouteNode : NavigationAction.Allow;
            if (url.AbsoluteUri == "about:blank" || (url.Scheme == "blob" &&
                url.AbsoluteUri.StartsWith("blob:" + origin.GetLeftPart(UriPartial.Authority) + "/", StringComparison.Ordinal)))
                return NavigationAction.Allow;
            return userInitiated && External(url) ? NavigationAction.External : NavigationAction.Cancel;
        }

        internal static string Profile(string account, string node)
        {
            using (var sha = SHA256.Create()) {
                var key = $"{Relay.AbsoluteUri}\n{account.Length}:{account}{node.Length}:{node}";
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "").ToLowerInvariant();
            }
        }

        internal static string Filename(string value)
        {
            var name = Regex.Replace(Regex.Split(value ?? "", @"[\\/]").Last(), @"[<>:""|?*\x00-\x1f]", "_").TrimEnd('.', ' ');
            if (name.Length == 0) return "download";
            if (Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(\.|$)", RegexOptions.IgnoreCase)) name = "_" + name;
            return name;
        }
    }

    internal sealed class Renewal
    {
        private bool used;
        internal bool TryAgain() { if (used) return false; used = true; return true; }
        internal void Completed() => used = false;
    }
}
