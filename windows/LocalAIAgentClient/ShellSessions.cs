using Microsoft.Web.WebView2.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LocalAIAgentClient
{
    internal sealed partial class ShellWindow
    {
        private readonly List<BrowserPage> pages = new List<BrowserPage>();
        private readonly List<BrowserPage> nodes = new List<BrowserPage>();
        private readonly List<BrowserPage> recent = new List<BrowserPage>();
        private BrowserPage local, picker, lastRelay;
        private Host connected;
        private Uri restore;
        private bool signing, closed, remote, modeChosen;
        private int revision, probe;
        private string installError;
        private bool accountWarningShown;
        private LocalBackend Backend => App.Backend;
        private static string ModeFile => Path.Combine(DesktopApp.Root, "last-mode");

        private async Task<BrowserPage> NewPage(string profile, Uri origin, string account = null, string node = null, bool priv = false)
        {
            var p = new BrowserPage(this, this, profile, priv, origin, account, node);
            pages.Add(p);
            body.Children.Insert(0, p.View);
            try {
                await p.Initialize();
                p.View.Visibility = Visibility.Collapsed;
                return p;
            } catch { RemovePage(p); throw; }
        }

        private void RemovePage(BrowserPage page)
        {
            pages.Remove(page); body.Children.Remove(page.View); page.Dispose();
        }

        internal async Task<BrowserPage> CreatePopup(BrowserPage parent)
        {
            var popup = new Window { Owner = this, Title = Title, Width = 900, Height = 640 };
            var page = new BrowserPage(this, popup, parent.Profile, parent.Private, parent.Origin, parent.Account, parent.Node);
            popup.Content = page.View; popup.Closed += (_, __) => page.Dispose();
            popup.Activated += (_, __) => App.Recent = this; popup.Show();
            try { await page.Initialize(); return page; } catch { popup.Close(); throw; }
        }

        internal void ActivatePage(BrowserPage p)
        {
            if (closed || p.Disposed) return;
            if (Current != p) { revision++; if (Current != null) Current.View.Visibility = Visibility.Collapsed; }
            navigationError.Visibility = Visibility.Collapsed;
            Current = p; remote = !p.Local;
            if (remote) lastRelay = p;
            notice.Visibility = Visibility.Collapsed; p.View.Visibility = Visibility.Visible;
            if (p.Node != null) {
                if (!nodes.Contains(p)) nodes.Add(p);
                recent.Remove(p); recent.Add(p);
            }
            UpdateBar();
        }

        internal void Receive(Uri link)
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Activate();
            if (link != null) { modeChosen = true; remote = true; Run(() => StartPicker(Current?.Account ?? App.Accounts.Saved.FirstOrDefault()?.id, link)); }
        }

        private void Switch(bool relay, bool persist)
        {
            if (persist) File.WriteAllText(ModeFile, relay ? "relay" : "local");
            modeChosen = true; revision++; remote = relay;
            if (relay) {
                if (lastRelay != null && !lastRelay.Disposed && (lastRelay == picker || nodes.Contains(lastRelay))) ActivatePage(lastRelay);
                else if (recent.Count > 0) ActivatePage(recent.Last());
                else if (picker != null) ActivatePage(picker);
                else Run(() => StartPicker(App.Accounts.Saved.FirstOrDefault()?.id));
            } else {
                if (Current != local && Current != null) Current.View.Visibility = Visibility.Collapsed;
                Current = local;
                if (local != null && local.Loaded) ActivatePage(local);
                else Notice(NoticeKind.Busy, "正在连接本机后台…", "", "正在检测这台电脑上的后台");
                HostChanged();
            }
        }

        private void HostChanged() { if (modeChosen && !remote && !closed && !closeAfterInstall) Run(Discover); }
        private void InstallProgress()
        {
            if (closeAfterInstall && !Backend.Installing) { Close(); return; }
            if (closed || remote || !Backend.Installing) return;
            if (Backend.SkippingStart) {
                NoticeWithIcon(NoticeKind.Busy, "download", Backend.Registering ? "安装完成后将暂缓启动" : "正在取消下载…", Backend.Log, null);
                return;
            }
            NoticeWithIcon(NoticeKind.Busy, "download", Backend.Registering ? "正在安装本机后台…" : "正在下载本机后台…", Backend.Log,
                Backend.Registering ? "即将完成，请稍候" : "首次使用需要下载一次，之后无需重复安装",
                (Backend.Registering ? "完成安装，暂不启动" : "取消下载", Backend.Cancel),
                ("切换到远程", () => Switch(true, true)));
            detail.ScrollToEnd();
        }

        private async Task Discover()
        {
            var generation = ++probe;
            if (Backend.Installing) { InstallProgress(); return; }
            var host = Backend.Read();
            bool running = await Backend.Running(host);
            if (closed || remote || generation != probe) return;
            if (running) {
                if (local == null) {
                    var p = await NewPage("local", host.Origin);
                    if (closed || remote || generation != probe) { RemovePage(p); return; }
                    local = p;
                }
                ActivatePage(local);
                if (connected?.url == host.url && connected?.token == host.token && (local.Loaded || signing)) return;
                local.Navigation.Renewal.Completed();
                await Login(host, restore ?? local.LastDocument);
                return;
            }
            connected = null;
            if (local != null) local.Loaded = false;
            if (Backend.Executable() != null) Notice(NoticeKind.Idle, "本机后台尚未运行", "", "后台已安装，启动后即可使用", ("启动本机后台", StartBackend), ("切换到远程", () => Switch(true, true)));
            else if (Backend.Attempted) Notice(NoticeKind.Error, installError == null ? "本机后台尚未安装" : "本机后台安装失败",
                installError == null ? Backend.Log : installError + (string.IsNullOrEmpty(Backend.Log) ? "" : "\n\n" + Backend.Log),
                installError == null ? "需要先安装后台，客户端才能连接这台电脑" : "安装没有完成，可以重试或复制命令手动安装", ("重试安装", Install), ("复制安装命令", () => Clipboard.SetText(LocalBackend.Command)));
            else Install();
        }

        private void StartBackend()
        {
            Backend.Start();
            Notice(NoticeKind.Busy, "正在启动本机后台…", "", "启动后会自动连接", ("重新检测", HostChanged));
        }
        private void Install() => Run(async () => {
            installError = null;
            try { await Backend.Install(); }
            catch (Exception ex) { installError = ex.Message; if (!remote && !closed && !closeAfterInstall) await Discover(); }
        });

        private async Task Login(Host host, Uri target)
        {
            connected = host; signing = true;
            restore = Routes.Restore(host.Origin, target);
            if (local.Origin != host.Origin) await local.SetOrigin(host.Origin);
            if (!closed && connected == host) local.Core.Navigate(Routes.SignIn(host.Origin, host.token).AbsoluteUri);
        }

        internal async Task LocalFinished(BrowserPage p, CoreWebView2NavigationCompletedEventArgs e)
        {
            var address = p.Address;
            if (connected == null || !Routes.SameOrigin(p.Navigation.Requested, connected.Origin)) return;
            var response = p.Navigation.Response(e.NavigationId, e.HttpStatusCode, e.IsSuccess,
                e.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionAborted);
            if (response == LocalResponse.Ignore) return;
            if (response == LocalResponse.Retry) {
                await Login(Backend.Read() ?? throw new IOException("没有可用的独立后台描述。"), restore ?? p.Navigation.Requested);
                return;
            }
            if (response == LocalResponse.Unauthorized) {
                signing = false; restore = null; p.Loaded = false;
                if (!remote) Notice(NoticeKind.Error, "本机认证失败", "续签后后台仍返回 HTTP 401。", null, ("重新连接", () => { connected = null; HostChanged(); }));
                return;
            }
            if (response == LocalResponse.Interrupted && p.LastDocument != null && ShowingPage) {
                if (!remote && Current == p) {
                    navigationError.Text = "请求已中断 · " + e.WebErrorStatus + " · HTTP " + e.HttpStatusCode;
                    navigationError.Visibility = Visibility.Visible;
                }
                return;
            }
            if (response == LocalResponse.Failed || response == LocalResponse.Interrupted) {
                signing = false; p.Loaded = false;
                if (!remote) Notice(NoticeKind.Error, "本机页面加载失败", e.WebErrorStatus + " · HTTP " + e.HttpStatusCode, null, ("重新连接", HostChanged));
                return;
            }
            if (!Routes.SameOrigin(address, connected.Origin)) return;
            if (Current == p) navigationError.Visibility = Visibility.Collapsed;
            if (signing) {
                signing = false;
                if (restore != null && address.AbsoluteUri.TrimEnd('?') != restore.AbsoluteUri.TrimEnd('?')) {
                    p.Core.Navigate(restore.AbsoluteUri); return;
                }
            }
            restore = null; p.Navigation.Renewal.Completed(); p.Loaded = true; p.LastDocument = address; UpdateBar();
        }

        internal void DownloadStarted(BrowserPage page)
        {
            if (Current == page) navigationError.Visibility = Visibility.Collapsed;
            if (restore == null) return;
            var previous = page.LastDocument;
            restore = null; signing = false; page.Navigation.Renewal.Completed();
            if (previous != null) Dispatcher.BeginInvoke(new Action(() => {
                if (!page.Disposed) page.Core.Navigate(Routes.Restore(page.Origin, previous).AbsoluteUri);
            }));
        }

        private void SelectAccount()
        {
            var accounts = App.Accounts.Saved.ToList();
            if (accounts.Count == 0) { Run(() => StartPicker(null)); return; }
            var m = new ContextMenu { PlacementTarget = tabs };
            foreach (var a in accounts) {
                var item = new MenuItem { Header = a.email }; item.Click += (_, __) => Run(() => StartPicker(a.id)); m.Items.Add(item);
            }
            var other = new MenuItem { Header = "登录其他账号…" }; other.Click += (_, __) => Run(() => StartPicker(null)); m.Items.Add(other);
            m.IsOpen = true;
        }

        private async Task StartPicker(string account, Uri target = null)
        {
            if (!accountWarningShown && App.Accounts.LoadError != null) {
                accountWarningShown = true;
                MessageBox.Show(this, "读取已保存的 Relay 账号失败，请重新登录。\n" + App.Accounts.LoadError,
                    "Local AI Agent", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            var generation = ++revision;
            var p = await NewPage("picker-" + Guid.NewGuid().ToString("N"), Routes.Relay, account, priv: true);
            if (closed || !remote || revision != generation) { RemovePage(p); return; }
            App.Accounts.Apply(p.Core, App.Accounts.Find(account)); p.PendingTarget = target;
            var old = picker; picker = p; ActivatePage(p); if (old != null) RemovePage(old);
            p.Core.Navigate(new Uri(Routes.Relay, "login").AbsoluteUri);
        }

        internal void RouteNode(BrowserPage source, Uri uri)
        {
            if (source.Popup) { source.Window.Close(); remote = true; }
            if (source == picker) Run(() => VerifyPicker(picker, uri));
            else Run(() => StartPicker(source.Account, Routes.Node(uri) == null ? null : uri));
        }

        internal async Task VerifyPicker(BrowserPage p, Uri target)
        {
            var generation = ++revision;
            var address = p.Address;
            if (address?.AbsolutePath != "/nodes" || !Routes.SameOrigin(address, Routes.Relay)) return;
            var cookie = await RelayAccounts.Session(p.Core);
            if (cookie == null) throw new InvalidDataException("请重新登录 Relay。");
            var id = Routes.Node(target);
            var selection = await App.Accounts.Verify(cookie.Value, id);
            if (closed || generation != revision || Current != p || p.Address != address) return;
            var verified = await RelayAccounts.Session(p.Core);
            if (closed || generation != revision || Current != p || p.Address != address || verified?.Value != cookie.Value) return;
            p.PickerSessions.TryGetValue(selection.account.id, out var original);
            var latest = App.Accounts.Find(selection.account.id)?.session;
            if (latest != original && latest != verified.Value) throw new InvalidDataException("此账号已重新登录，请重新打开节点选择页。");
            App.Accounts.Remember(selection.account, verified);
            p.PickerSessions[selection.account.id] = verified.Value; p.Account = selection.account.id;
            if (id == null) return;
            var explicitTarget = p.PendingTarget != null; p.PendingTarget = null;
            var profile = Routes.Profile(p.Account, id);
            var found = pages.Find(page => page.Profile == profile);
            if (found == null) {
                found = await NewPage(profile, Routes.Relay, p.Account, id);
                if (closed || generation != revision || Current != p) { RemovePage(found); return; }
                App.Accounts.Apply(found.Core, App.Accounts.Find(p.Account));
                found.Label = selection.name; ActivatePage(found); found.Core.Navigate(target.AbsoluteUri);
            } else { ActivatePage(found); if (explicitTarget) found.Core.Navigate(target.AbsoluteUri); }
        }

        private void CloseNode(BrowserPage p)
        {
            nodes.Remove(p); recent.Remove(p);
            if (Current != p) { UpdateBar(); return; }
            if (recent.Count > 0) ActivatePage(recent.Last());
            else Run(() => StartPicker(p.Account));
        }
    }
}
