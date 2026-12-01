using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace LocalAIAgentClient
{
    internal sealed class BrowserPage : IDisposable
    {
        private sealed class WorkbenchView : WebView2
        {
            private readonly ShellWindow shell;

            internal WorkbenchView(ShellWindow shell) { this.shell = shell; }

            // The WPF SDK forwards the controller's AcceleratorKeyPressed here.
            protected override void OnPreviewKeyDown(KeyEventArgs e)
            {
                shell.HandleShortcut(e);
                if (!e.Handled) base.OnPreviewKeyDown(e);
            }
        }

        internal readonly WebView2 View;
        internal CoreWebView2 Core => View.CoreWebView2;
        internal readonly ShellWindow Shell;
        internal readonly Window Window;
        internal readonly string Profile;
        internal readonly bool Private;
        internal readonly string Node;
        internal string Account, Label;
        internal Uri Origin { get; private set; }
        internal Uri Address => Uri.TryCreate(Core?.Source, UriKind.Absolute, out var u) ? u : null;
        internal Uri LastDocument, PendingTarget;
        internal readonly LocalNavigation Navigation = new LocalNavigation();
        internal Dictionary<string, string> PickerSessions;
        internal bool Loaded, Disposed;
        internal Color? Theme;
        internal bool Local => Profile == "local";
        internal bool Popup => Window != Shell;
        internal bool Foreground => Window.IsActive && (Popup || (Shell.Current == this && Shell.ShowingPage));
        internal readonly DownloadTray Downloads;
        private bool suspending, collapsedForMinimize;
        private readonly List<CoreWebView2DownloadOperation> downloads = new List<CoreWebView2DownloadOperation>();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 280000000 };
        private string scriptId;
        internal static string Script {
            get { using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DesktopBridge.js"))
                  using (var reader = new StreamReader(stream)) return reader.ReadToEnd(); }
        }

        internal BrowserPage(ShellWindow shell, Window window, string profile, bool priv, Uri origin, string account = null, string node = null)
        {
            Shell = shell; Window = window; Profile = profile; Private = priv; Origin = origin; Account = account; Node = node;
            Downloads = Popup ? new DownloadTray() : shell.Downloads;
            View = Popup ? new WebView2() : new WorkbenchView(shell);
        }

        internal void Show()
        {
            collapsedForMinimize = false;
            if (Core != null && Core.IsSuspended) Core.Resume();
            View.Visibility = Visibility.Visible;
        }

        internal void Hide()
        {
            collapsedForMinimize = false;
            View.Visibility = Visibility.Collapsed;
            if (Node != null || Local) View.Dispatcher.BeginInvoke(new Action(() => Shell.Run(SuspendIfHidden)),
                System.Windows.Threading.DispatcherPriority.ContextIdle);
        }

        internal async Task SuspendIfHidden()
        {
            if (!PageSuspension.Eligible(Node != null, Local, Popup, Disposed, downloads.Count) || suspending ||
                Core == null || (Local && !Loaded)) return;
            if (View.Visibility == Visibility.Visible) {
                if (!Shell.MinimizeIdle || Shell.Current != this || !Shell.ShowingPage) return;
                // 最小化仍会保留 WPF 控件的 Visible 状态，先隐藏再请求 WebView2 挂起。
                collapsedForMinimize = true;
                View.Visibility = Visibility.Collapsed;
            }
            if (Core.IsSuspended) return;
            suspending = true;
            try {
                if (await Core.TrySuspendAsync() && !Disposed && View.Visibility == Visibility.Visible) Core.Resume();
            } finally { suspending = false; }
        }

        internal void RestoreFromMinimize()
        {
            if (collapsedForMinimize && !Disposed) Show();
        }

        internal async Task Initialize()
        {
            await DesktopApp.Instance.BrowserReady;
            if (Disposed) return;
            if (Private && !Popup) PickerSessions = DesktopApp.Instance.Accounts.Saved.ToDictionary(a => a.id, a => a.session);
            var env = DesktopApp.Instance.Browser;
            var options = env.CreateCoreWebView2ControllerOptions();
            options.ProfileName = Profile; options.IsInPrivateModeEnabled = Private;
            await View.EnsureCoreWebView2Async(env, options);
            if (Disposed) return;
            Core.Settings.AreHostObjectsAllowed = false;
            if (!Local) Core.Settings.UserAgent += " " + DesktopApp.UserAgent;
            if (Node != null) DesktopApp.Instance.Accounts.Attach(Core, Account);
            await SetOrigin(Origin);
            Core.WebMessageReceived += Received;
            Core.SourceChanged += (_, e) => {
                if (!e.IsNewDocument && Routes.SameOrigin(Address, Origin) && Loaded) LastDocument = Address;
            };
            Core.NavigationStarting += (_, e) => {
                if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri)) { e.Cancel = true; return; }
                var action = Routes.Navigation(uri, Origin, Node, Local, e.IsUserInitiated);
                if (action == NavigationAction.Allow) {
                    if (Local && !Popup) Navigation.Begin(e.NavigationId, uri);
                    return;
                }
                e.Cancel = true;
                if (action == NavigationAction.External) Shell.Run(() => { DesktopApp.External(uri); return Task.CompletedTask; });
                else if (action == NavigationAction.RouteNode && (Shell.Current == this || Popup)) Shell.RouteNode(this, uri);
            };
            Core.NavigationCompleted += (_, e) => Shell.Run(async () => {
                if (Disposed || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                if (Local && !Popup) {
                    await Shell.LocalFinished(this, e);
                    await SuspendIfHidden();
                    return;
                }
                Loaded = e.IsSuccess && e.HttpStatusCode < 400;
                if (Loaded) LastDocument = Address;
                Shell.UpdateBar();
                await SuspendIfHidden();
                if (!Local && !Popup && Node == null && Address?.AbsolutePath == "/nodes" && Shell.Current == this)
                    await Shell.VerifyPicker(this, PendingTarget);
            });
            if (Node != null) Core.WebResourceResponseReceived += (_, e) => {
                if (Routes.SameOrigin(new Uri(e.Request.Uri), Origin) && e.Response.Headers.Contains("Set-Cookie"))
                    Shell.Run(() => DesktopApp.Instance.Accounts.Renew(Core, Account));
            };
            Core.NewWindowRequested += async (_, e) => {
                if (!Foreground) { e.Handled = true; return; }
                var defer = e.GetDeferral();
                e.Handled = true;
                try {
                    var target = new Uri(e.Uri);
                    if (Routes.SameOrigin(target, Origin)) {
                        if (!Local && Routes.Node(target) != Node && Routes.Node(target) != null) Shell.RouteNode(this, target);
                        else e.NewWindow = (await Shell.CreatePopup(this)).Core;
                    } else if (e.IsUserInitiated && Routes.External(target)) DesktopApp.External(target);
                } catch (Exception ex) { Shell.Error(ex); }
                finally { defer.Complete(); }
            };
            Core.WindowCloseRequested += (_, __) => { if (Popup) Window.Close(); };
            Core.DownloadStarting += Download;
        }

        internal async Task SetOrigin(Uri origin)
        {
            Origin = origin;
            if (scriptId != null) Core.RemoveScriptToExecuteOnDocumentCreated(scriptId);
            scriptId = await Core.AddScriptToExecuteOnDocumentCreatedAsync(Script.Replace("__ORIGIN__", json.Serialize(origin.GetLeftPart(UriPartial.Authority))));
        }

        private async void Received(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var source) || !Routes.SameOrigin(source, Origin) || Address != source) return;
            Dictionary<string, object> msg;
            try { msg = json.Deserialize<Dictionary<string, object>>(e.WebMessageAsJson); } catch (ArgumentException) { return; }
            if (msg == null || !msg.TryGetValue("id", out var id) || !msg.TryGetValue("documentId", out var documentId)) return;
            object result = true;
            string error = null;
            try {
                var method = (string)msg["method"];
                var args = (Dictionary<string, object>)msg["params"];
                if (!Foreground && method != "getAppInfo" && method != "setChrome") throw new InvalidOperationException("页面在后台。");
                switch (method) {
                    case "getAppInfo": result = new { platform = "windows", version = DesktopApp.Version, osVersion = Environment.OSVersion.VersionString }; break;
                    case "openExternalURL": DesktopApp.External(new Uri((string)args["url"], UriKind.Absolute)); break;
                    case "copyText": Clipboard.SetText((string)args["text"]); break;
                    case "saveBase64":
                        var text = (string)args["dataBase64"];
                        if (text.Length > 279620268) throw new InvalidDataException("文件超过 200 MB。");
                        var bytes = await Task.Run(() => Convert.FromBase64String(text));
                        if (Disposed || !Foreground || Address != source) throw new InvalidOperationException("页面已切换。");
                        var path = SavePath((string)args["filename"]);
                        if (path == null) throw new OperationCanceledException("保存已取消。");
                        await Task.Run(() => File.WriteAllBytes(path, bytes));
                        result = new { filename = Path.GetFileName(path) }; break;
                    case "setChrome":
                        var color = (string)args["color"];
                        if (!Regex.IsMatch(color, "^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$")) throw new InvalidDataException("主题色无效。");
                        Theme = (Color)ColorConverter.ConvertFromString(color); Shell.UpdateBar(); break;
                    default: throw new InvalidOperationException("未知的桌面操作。");
                }
            } catch (Exception ex) { error = ex.Message; }
            if (!Disposed && Address == source) Core.PostWebMessageAsJson(json.Serialize(new { documentId, id, result, error }));
        }

        private string SavePath(string name)
        {
            var dialog = new SaveFileDialog { FileName = Routes.Filename(name), OverwritePrompt = true };
            return dialog.ShowDialog(Window) == true ? dialog.FileName : null;
        }

        private void Download(object sender, CoreWebView2DownloadStartingEventArgs e)
        {
            e.Handled = true;
            var op = e.DownloadOperation;
            if (!Foreground) { e.Cancel = true; return; }
            var dir = Path.Combine(Path.GetTempPath(), "LocalAIAgentClient-Downloads", Process.GetCurrentProcess().Id.ToString(), Guid.NewGuid().ToString("N"));
            try { Directory.CreateDirectory(dir); }
            catch (Exception ex) { e.Cancel = true; Shell.Error(ex); return; }
            var name = Routes.Filename(e.ResultFilePath);
            var file = Path.Combine(dir, name);
            e.ResultFilePath = file;
            downloads.Add(op);
            var endProgress = Downloads.Track(op, name);
            if (Local && !Popup && Navigation.ConfirmDownload(new Uri(op.Uri))) Shell.DownloadStarted(this);
            void Finished(object _, object __) {
                if (op.State == CoreWebView2DownloadState.InProgress) return;
                op.StateChanged -= Finished;
                downloads.Remove(op);
                endProgress();
                Shell.Run(async () => {
                    try {
                        if (Disposed) return;
                        if (op.State == CoreWebView2DownloadState.Completed) {
                            if (!Popup) Shell.ActivatePage(this);
                            Window.Activate();
                            var target = SavePath(name);
                            if (target != null) await Task.Run(() => File.Copy(file, target, true));
                        } else if (op.InterruptReason != CoreWebView2DownloadInterruptReason.UserCanceled)
                            throw new IOException("下载中断：" + op.InterruptReason);
                    } finally { Directory.Delete(dir, true); await SuspendIfHidden(); }
                });
            }
            op.StateChanged += Finished;
        }

        internal void CancelDownloads() { foreach (var d in downloads.ToArray()) d.Cancel(); }
        public void Dispose()
        {
            if (Disposed) return;
            Disposed = true;
            CancelDownloads();
            if (Core != null) DesktopApp.Instance.Accounts.Detach(Core);
            View.Dispose();
        }
    }
}
