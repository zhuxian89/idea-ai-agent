using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace LocalAIAgentClient
{
    internal sealed class Account
    {
        public string id { get; set; }
        public string email { get; set; }
        public string session { get; set; }
        public DateTime expiry { get; set; }
        public bool secure { get; set; }
        public CoreWebView2CookieSameSiteKind sameSite { get; set; }
    }

    internal sealed class RelayAccounts
    {
        private const string CookieName = "mindfs_cloud_session";
        private readonly string path;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly List<Account> saved = new List<Account>();
        internal string LoadError { get; private set; }
        private readonly Dictionary<CoreWebView2, string> pages = new Dictionary<CoreWebView2, string>();
        internal IEnumerable<Account> Saved => saved.AsEnumerable().Reverse();

        internal RelayAccounts(string root)
        {
            path = Path.Combine(root, "relay.accounts");
            try {
                var bytes = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
                var data = Encoding.UTF8.GetString(bytes).Trim();
                if (!data.StartsWith("[", StringComparison.Ordinal) || !data.EndsWith("]", StringComparison.Ordinal))
                    throw new InvalidDataException("账号文件应包含完整的账号列表。");
                var accounts = json.Deserialize<List<Account>>(data);
                if (accounts == null || accounts.Any(a => string.IsNullOrEmpty(a?.id) || string.IsNullOrEmpty(a.email) || string.IsNullOrEmpty(a.session)) ||
                    accounts.Select(a => a.id).Distinct().Count() != accounts.Count)
                    throw new InvalidDataException("账号记录缺少登录信息或含重复账号。");
                saved.AddRange(accounts);
            } catch (FileNotFoundException) {
                // A new client has no saved accounts yet.
            } catch (Exception ex) when (ex is CryptographicException || ex is IOException || ex is UnauthorizedAccessException ||
                ex is InvalidDataException || ex is InvalidCastException || ex is ArgumentException || ex is InvalidOperationException || ex is FormatException || ex is OverflowException) {
                DesktopApp.Log("读取已保存的 Relay 账号", ex);
                LoadError = ex.Message;
            }
        }

        internal static async Task<CoreWebView2Cookie> Session(CoreWebView2 core) =>
            (await core.CookieManager.GetCookiesAsync(Routes.Relay.AbsoluteUri)).FirstOrDefault(c =>
                c.Name == CookieName && c.Domain == Routes.Relay.Host && c.Path == "/" && c.IsHttpOnly && !c.IsSession &&
                c.Expires.ToUniversalTime() > DateTime.UtcNow);

        internal void Apply(CoreWebView2 core, Account account)
        {
            if (account == null || account.expiry.ToUniversalTime() <= DateTime.UtcNow) return;
            var jar = core.CookieManager;
            var c = jar.CreateCookie(CookieName, account.session, Routes.Relay.Host, "/");
            c.Expires = account.expiry.ToUniversalTime(); c.IsHttpOnly = true; c.IsSecure = account.secure; c.SameSite = account.sameSite;
            jar.AddOrUpdateCookie(c);
        }

        internal void Attach(CoreWebView2 core, string id) => pages[core] = id;
        internal void Detach(CoreWebView2 core) => pages.Remove(core);
        internal Account Find(string id) => saved.Find(a => a.id == id);
        internal void Remember(Account identity, CoreWebView2Cookie cookie)
        {
            var old = Find(identity.id);
            if (old?.session == cookie.Value && old.expiry.ToUniversalTime() >= cookie.Expires.ToUniversalTime()) return;
            identity.session = cookie.Value; identity.expiry = cookie.Expires.ToUniversalTime();
            identity.secure = cookie.IsSecure; identity.sameSite = cookie.SameSite;
            var next = saved.Where(a => a.id != identity.id).Append(identity).ToList();
            var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(next)), null, DataProtectionScope.CurrentUser);
            var temp = path + ".new";
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) {
                var backup = LoadError == null ? null : path + "." + Guid.NewGuid().ToString("N") + ".bak";
                File.Replace(temp, path, backup);
            } else File.Move(temp, path);
            LoadError = null;
            saved.Clear(); saved.AddRange(next);
            foreach (var pair in pages.Where(p => p.Value == identity.id)) Apply(pair.Key, identity);
        }

        internal async Task Renew(CoreWebView2 core, string id)
        {
            var cookie = await Session(core);
            if (cookie == null || !pages.TryGetValue(core, out var attached) || attached != id) return;
            var old = Find(id);
            if (old == null) return;
            if (cookie.Value != old.session || cookie.Expires.ToUniversalTime() < old.expiry.ToUniversalTime()) { Apply(core, old); return; }
            if (cookie.Expires.ToUniversalTime() > old.expiry.ToUniversalTime())
                Remember(new Account { id = id, email = old.email }, cookie);
        }

        internal sealed class Node { public string id { get; set; } public string name { get; set; } }
        internal async Task<(Account account, List<Node> nodes)> Verify(string cookie, bool listNodes)
        {
            using (var handler = new HttpClientHandler { AllowAutoRedirect = false }) {
                handler.CookieContainer.Add(Routes.Relay, new Cookie(CookieName, cookie, "/"));
                using (var http = new HttpClient(handler) { BaseAddress = Routes.Relay, Timeout = TimeSpan.FromSeconds(10) }) {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd(DesktopApp.UserAgent);
                    using (var response = await http.GetAsync("api/auth/me")) {
                        if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden ||
                            response.StatusCode == HttpStatusCode.Redirect) return (null, null);
                        response.EnsureSuccessStatusCode();
                        var account = json.Deserialize<Account>(await response.Content.ReadAsStringAsync());
                        if (string.IsNullOrEmpty(account?.id) || string.IsNullOrEmpty(account.email))
                            throw new InvalidDataException("Relay 返回的账号信息不完整。");
                        var nodes = listNodes ? json.Deserialize<List<Node>>(await http.GetStringAsync("api/nodes")) : null;
                        if (listNodes && nodes == null) throw new InvalidDataException("Relay 返回的节点列表为空。");
                        return (account, nodes);
                    }
                }
            }
        }
    }
}
