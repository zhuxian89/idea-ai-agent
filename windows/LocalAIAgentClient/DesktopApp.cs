using Microsoft.Web.WebView2.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace LocalAIAgentClient
{
    internal sealed class DesktopApp : Application
    {
        internal static readonly string Version = typeof(DesktopApp).Assembly.GetName().Version.ToString(3);
        internal static readonly string UserAgent = "LocalAIAgentApp/" + Version;
        internal const string RuntimeURL = "https://developer.microsoft.com/microsoft-edge/webview2/";
        internal static readonly string Root = Environment.GetEnvironmentVariable("LOCAL_AI_CLIENT_DATA_DIR") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalAIAgentClient");
        internal static DesktopApp Instance => (DesktopApp)Current;
        internal CoreWebView2Environment Browser;
        internal LocalBackend Backend;
        internal RelayAccounts Accounts;
        internal ShellWindow Recent;
        private static readonly SecurityIdentifier User = WindowsIdentity.GetCurrent().User;
        private static readonly string Pipe = "LocalAIAgentClient-" + User.Value;
        private NamedPipeServerStream listener;

        [STAThread]
        public static void Main(string[] args)
        {
            var link = args.Length == 1 ? Routes.DeepLink(args[0]) : null;
            if (args.Length != 0 && link == null) return;
            using (var mutex = new Mutex(true, @"Local\" + Pipe, out var first)) {
                if (!first) {
                    try {
                        using (var pipe = new NamedPipeClientStream(".", Pipe, PipeDirection.Out)) {
                            pipe.Connect(5000);
                            using (var writer = new BinaryWriter(pipe, Encoding.UTF8)) writer.Write(link == null ? "" : args[0]);
                        }
                    } catch (IOException ex) { MessageBox.Show(ex.Message, "Local AI Agent"); }
                    catch (TimeoutException ex) { MessageBox.Show(ex.Message, "Local AI Agent"); }
                    return;
                }
                var app = new DesktopApp { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Startup += async (_, __) => {
                    try {
                        Directory.CreateDirectory(Root);
                        await app.InitBrowser();
                        app.Accounts = new RelayAccounts(Root);
                        app.Backend = new LocalBackend(app.Dispatcher);
                        app.NewWindow(link);
                        app.ShutdownMode = ShutdownMode.OnLastWindowClose;
                        await app.Listen();
                    } catch (Exception ex) { MessageBox.Show(ex.Message, "Local AI Agent"); app.Shutdown(1); }
                };
                app.Exit += (_, __) => { app.listener?.Dispose(); app.Backend?.Dispose(); };
                app.Run();
            }
        }

        private async Task InitBrowser()
        {
            try {
                CoreWebView2Environment.SetLoaderDllFolderPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtimes", "win-x64", "native"));
                var version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (CoreWebView2Environment.CompareBrowserVersions(version, "141.0.3537.50") < 0)
                    throw new NotSupportedException("当前 WebView2 为 " + version + "，客户端要求 141.0.3537.50 或更新版本。");
                Browser = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Root, "WebView2"));
                Browser.CreateCoreWebView2ControllerOptions();
            } catch (Exception ex) {
                if (MessageBox.Show("请安装或更新 Microsoft Edge WebView2 Runtime。打开微软下载页？\n" + ex.Message,
                    "Local AI Agent", MessageBoxButton.YesNo) == MessageBoxResult.Yes) External(new Uri(RuntimeURL));
                throw;
            }
        }

        internal void NewWindow(Uri link = null) { var w = new ShellWindow(link); w.Show(); }

        private async Task Listen()
        {
            var acl = new PipeSecurity();
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new PipeAccessRule(User, PipeAccessRights.FullControl, AccessControlType.Allow));
            while (!Dispatcher.HasShutdownStarted) {
                using (listener = new NamedPipeServerStream(Pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous, 0, 16384, acl)) {
                    await listener.WaitForConnectionAsync();
                    string raw;
                    try { raw = await Task.Run(() => { using (var reader = new BinaryReader(listener, Encoding.UTF8, true)) return reader.ReadString(); }); }
                    catch (IOException) { continue; }
                    var link = Routes.DeepLink(raw);
                    if (raw.Length > 0 && link == null) continue;
                    if (Recent == null) NewWindow(link); else Recent.Receive(link);
                }
            }
        }

        internal static void External(Uri url)
        {
            if (!Routes.External(url)) throw new InvalidOperationException("不支持此链接。");
            Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
        }
    }
}
