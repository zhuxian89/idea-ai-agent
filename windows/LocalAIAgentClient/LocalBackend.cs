using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace LocalAIAgentClient
{
    internal sealed class LocalBackend : IDisposable
    {
        internal const string Command = "irm https://raw.githubusercontent.com/zhuxian89/local-ai-agent/main/scripts/install.ps1 | iex";
        private readonly LocalDiscovery discovery = new LocalDiscovery(
            Environment.GetEnvironmentVariable("IDE_AGENT_REMOTE_HOST_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LocalAIAgent", "remote"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "LocalAIAgent"),
            Environment.GetEnvironmentVariable("LOCAL_AI_CLIENT_BACKEND_PREFIX"));
        private readonly Dispatcher ui;
        private FileSystemWatcher watch;
        private readonly DispatcherTimer refreshTimer;
        internal readonly BackendProbe Probe = new BackendProbe();
        internal static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(20);
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        internal bool Starting { get; private set; }
        internal Exception StartError { get; private set; }
        private string stage;
        private Process download;
        private bool skipStart;
        internal bool Attempted { get; private set; }
        internal bool Installing => stage != null;
        internal bool SkippingStart => skipStart;
        internal bool Registering => Installing && File.Exists(Path.Combine(stage, "installing"));
        internal string Log { get; private set; } = "";
        internal event Action Changed;
        internal event Action Progress;

        internal LocalBackend(Dispatcher ui)
        {
            this.ui = ui;
            refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            refreshTimer.Tick += (_, __) => { refreshTimer.Stop(); Watch(); Changed?.Invoke(); };
            Watch();
        }

        private void Watch()
        {
            var dir = new DirectoryInfo(discovery.DirectoryPath);
            string filter = "*.json";
            while (!dir.Exists && dir.Parent != null) { filter = dir.Name; dir = dir.Parent; }
            if (watch != null && watch.Path == dir.FullName && watch.Filter == filter) return;
            var next = new FileSystemWatcher(dir.FullName, filter) {
                NotifyFilter = NotifyFilters.DirectoryName | NotifyFilters.FileName | NotifyFilters.LastWrite
            };
            void Refresh() => ui.BeginInvoke(new Action(() => { refreshTimer.Stop(); refreshTimer.Start(); }));
            next.Created += (_, __) => Refresh();
            next.Changed += (_, __) => Refresh();
            next.Deleted += (_, __) => Refresh();
            next.Renamed += (_, __) => Refresh();
            next.Error += (_, __) => Refresh();
            next.EnableRaisingEvents = true;
            watch?.Dispose();
            watch = next;
            // Close the gap if a missing parent appeared while the watcher was being installed.
            if (filter != "*.json" && Directory.Exists(Path.Combine(dir.FullName, filter))) Refresh();
        }

        internal Host Read() => discovery.Read();
        internal string Executable() => discovery.Executable();

        internal async Task Start()
        {
            if (Starting) return;
            Starting = true;
            StartError = null;
            Changed?.Invoke();
            try {
                var exe = Executable() ?? throw new FileNotFoundException("没有找到已安装的本机后台。");
                using (Process.Start(new ProcessStartInfo(exe, "-no-browser") { UseShellExecute = false, CreateNoWindow = true })) { }
                await Probe.WaitForStart(Read, StartTimeout, lifetime.Token);
            } catch (OperationCanceledException) when (lifetime.IsCancellationRequested) {
                return;
            } catch (Exception ex) {
                StartError = ex;
            } finally {
                Starting = false;
                if (StartError != null) DesktopApp.Log("启动本机后台", StartError);
                if (!lifetime.IsCancellationRequested) Changed?.Invoke();
            }
        }
        internal void Connected() => StartError = null;

        internal void Cancel()
        {
            if (!Installing) return;
            skipStart = true;
            try { File.Move(Path.Combine(stage, "pending"), Path.Combine(stage, "cancelled")); }
            catch (IOException ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException) {
                // A missing marker is expected after registration or a previous cancellation.
                if (ex is DirectoryNotFoundException || !Directory.Exists(stage))
                    Log += ex.Message + Environment.NewLine;
                Progress?.Invoke();
                return;
            }
            if (download != null && !download.HasExited) download.Kill();
            Progress?.Invoke();
        }

        internal async Task Install()
        {
            if (Installing) return;
            Attempted = true;
            skipStart = false;
            Log = "";
            var work = Path.Combine(Path.GetTempPath(), "LocalAIAgentClient-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            bool launch;
            stage = work;
            try {
                foreach (var file in new[] { "install.ps1", "download.ps1" }) {
                    using (var src = Assembly.GetExecutingAssembly().GetManifestResourceStream(file))
                    using (var dst = File.Create(Path.Combine(work, file))) src.CopyTo(dst);
                }
                File.WriteAllText(Path.Combine(work, "pending"), "");
                // File.Move on the same volume decides whether cancellation or registration owns this install.
                var script = @"$ErrorActionPreference='Stop'
[Console]::OutputEncoding=New-Object Text.UTF8Encoding($false)
$OutputEncoding=[Console]::OutputEncoding
Set-Location -LiteralPath $env:LOCAL_AI_CLIENT_INSTALL_WORK
& .\install.ps1 -BundledDownloader (Join-Path (Get-Location) 'download.ps1') -DeferStart -Prefix $env:LOCAL_AI_CLIENT_BACKEND_PREFIX -BeforeInstall {
    [IO.File]::Move((Join-Path $env:LOCAL_AI_CLIENT_INSTALL_WORK 'pending'), (Join-Path $env:LOCAL_AI_CLIENT_INSTALL_WORK 'installing'))
}";
                var ps = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
                var info = new ProcessStartInfo(ps, "-NoProfile -NonInteractive -OutputFormat Text -ExecutionPolicy Bypass -EncodedCommand " +
                    Convert.ToBase64String(Encoding.Unicode.GetBytes(script))) {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                info.EnvironmentVariables["LOCAL_AI_CLIENT_INSTALL_WORK"] = work;
                info.EnvironmentVariables["TEMP"] = work;
                info.EnvironmentVariables["TMP"] = work;
                download = new Process { StartInfo = info };
                DataReceivedEventHandler line = (_, e) => { if (e.Data != null) ui.BeginInvoke(new Action(() => { Log += e.Data + Environment.NewLine; Progress?.Invoke(); })); };
                download.OutputDataReceived += line;
                download.ErrorDataReceived += line;
                download.Start(); download.BeginOutputReadLine(); download.BeginErrorReadLine();
                Progress?.Invoke();
                var clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                clock.Tick += (_, __) => { if (Registering) { clock.Stop(); Progress?.Invoke(); } };
                clock.Start();
                try { await Task.Run(() => download.WaitForExit()); } finally { clock.Stop(); }
                if (File.Exists(Path.Combine(work, "cancelled"))) { Log += "下载已取消。"; return; }
                if (download.ExitCode != 0) throw new InvalidOperationException("安装失败，退出码 " + download.ExitCode);
                launch = !skipStart;
            } finally {
                stage = null;
                download?.Dispose(); download = null;
                try { Directory.Delete(work, true); }
                catch (IOException ex) { Log += Environment.NewLine + ex.Message; }
                catch (UnauthorizedAccessException ex) { Log += Environment.NewLine + ex.Message; }
                Progress?.Invoke(); Changed?.Invoke();
            }
            if (launch) await Start();
        }

        public void Dispose() { lifetime.Cancel(); watch?.Dispose(); refreshTimer.Stop(); Probe.Dispose(); lifetime.Dispose(); }
    }
}
