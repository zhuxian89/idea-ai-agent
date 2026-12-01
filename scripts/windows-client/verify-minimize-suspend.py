"""Check that a minimized Windows client suspends its page and resumes it with the draft intact."""
import argparse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import threading
import time

from importlib.machinery import SourceFileLoader

session = SourceFileLoader("verify_local_session", str(Path(__file__).with_name("verify-local-session.py"))).load_module()
powershell = session.powershell
wait_for_text = session.wait_for_text

SHOW = """
    Add-Type -Namespace Native -Name Win -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);'
    [void][Native.Win]::ShowWindow((Get-Process -Id $env:TEST_PID).MainWindowHandle, [int]$env:TEST_COMMAND)
"""

TREE = """
    $ids = @([int]$env:TEST_PID); $all = Get-CimInstance Win32_Process
    do { $n = $ids.Count; $ids = @($ids + ($all | Where-Object { $ids -contains $_.ParentProcessId } | ForEach-Object ProcessId) | Select-Object -Unique) } while ($ids.Count -ne $n)
    $p = Get-Process -Id $ids -ErrorAction SilentlyContinue
    Write-Output ('{0} {1}' -f [math]::Round(($p | Measure-Object WorkingSet64 -Sum).Sum / 1MB), [math]::Round(($p | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB))
"""


def tree_memory(process):
    out = subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", TREE], capture_output=True, text=True, check=True,
                         env=dict(os.environ, TEST_PID=str(process.pid)), creationflags=subprocess.CREATE_NO_WINDOW).stdout.split()
    return int(out[0]), int(out[1])


def window(process, command):
    powershell(SHOW, TEST_PID=str(process.pid), TEST_COMMAND=str(command))


def verify(executable, root, delay, baseline):
    client, remote, prefix = root / "client", root / "remote", root / "backend"
    for directory in (client, remote, prefix):
        directory.mkdir()
    (client / "last-mode").write_text("local")
    shutil.copyfile(Path(os.environ["SystemRoot"]) / "System32" / "where.exe", prefix / "local-ai-agent.exe")
    beats = [0]
    logins = [0]

    class Backend(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def do_GET(self):
            status, body = 404, b""
            if self.path == "/?ide_token=test":
                logins[0] += 1
                self.send_response(303)
                self.send_header("Set-Cookie", "fixture=yes; Path=/; HttpOnly")
                self.send_header("Location", "/")
                self.end_headers()
                return
            if self.path == "/":
                status = 200 if self.headers.get("Cookie") == "fixture=yes" else 401
                body = (b'<input aria-label="Draft"><button onclick="document.querySelector(\'input\').value=\'Unsaved draft\'">Fill draft</button>'
                        b'<button onclick="this.textContent=document.querySelector(\'input\').value">Read draft</button>'
                        b'<script>setInterval(()=>fetch("/beat"),200)</script>')
            elif self.path == "/beat":
                beats[0] += 1
                status = 200
            self.send_response(status)
            self.send_header("Content-Type", "text/html")
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(body)

    def settled(seconds):
        before = beats[0]
        time.sleep(seconds)
        return beats[0] - before

    env = dict(os.environ, LOCAL_AI_CLIENT_DATA_DIR=str(client), LOCAL_AI_CLIENT_BACKEND_PREFIX=str(prefix),
               LOCAL_AI_CLIENT_SKIP_UPDATE_CHECK="1", IDE_AGENT_REMOTE_HOST_DIR=str(remote),
               IDE_AGENT_DATA_DIR=str(root / "data"), MINDFS_AGENTS_CONFIG=str(root / "agents.json"))
    with ThreadingHTTPServer(("127.0.0.1", 0), Backend) as server:
        origin = f"http://127.0.0.1:{server.server_port}"
        (remote / "host.json").write_text(json.dumps(dict(protocol=1, mode="standalone", url=origin, token="test")))
        threading.Thread(target=server.serve_forever, daemon=True).start()
        process = subprocess.Popen([str(executable)], env=env)
        try:
            wait_for_text(process, "本机，已连接")
            wait_for_text(process, "Fill draft", invoke=True)
            visible = settled(3)
            if visible < 5:
                raise AssertionError(f"Visible page produced only {visible} heartbeats")
            time.sleep(3)
            before = tree_memory(process)
            window(process, 6)
            time.sleep(delay - 5)
            if settled(3) == 0:
                raise AssertionError("Page was suspended before the minimize delay elapsed")
            time.sleep(15)
            idle = settled(5)
            minimized = tree_memory(process)
            window(process, 9)
            time.sleep(2)
            resumed = settled(3)
            restored = tree_memory(process)
            wait_for_text(process, "Read draft", invoke=True)
            wait_for_text(process, "Unsaved draft")
            print(f"visible heartbeats/3s: {visible}; minimized idle heartbeats/5s: {idle}; resumed heartbeats/3s: {resumed}; logins: {logins[0]}")
            print(f"working set / private MB  visible {before}, minimized {minimized}, restored {restored}")
            if not baseline and idle != 0:
                raise AssertionError(f"Minimized page kept running: {idle} heartbeats")
            if resumed < 5:
                raise AssertionError("Page did not resume after restore")
            if logins[0] != 1:
                raise AssertionError("Restoring the window triggered another sign-in")
        finally:
            try:
                powershell("$p = Get-Process -Id $env:TEST_PID -ErrorAction SilentlyContinue; if ($p) { [void]$p.CloseMainWindow() }", TEST_PID=str(process.pid))
                process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
            server.shutdown()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("client", type=Path, help="LocalAIAgentClient.exe from the build under test")
    parser.add_argument("--delay", type=int, default=30, help="minimize delay compiled into the client, in seconds")
    parser.add_argument("--baseline", action="store_true", help="measure an earlier client without requiring suspension")
    args = parser.parse_args()
    # 正式客户端按 Windows 用户单实例运行；已有实例会接收启动请求，临时数据目录无法隔离它。
    powershell("""
        $name = 'Local\\LocalAIAgentClient-' + [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        $mutex = $null
        if ([System.Threading.Mutex]::TryOpenExisting($name, [ref]$mutex)) {
            $mutex.Dispose()
            throw 'Run this test in a Windows user session without an active client.'
        }
    """)
    folder = Path(tempfile.mkdtemp())
    try:
        verify(args.client.resolve(strict=True), folder, args.delay, args.baseline)
    finally:
        deadline = time.monotonic() + 10
        while True:
            try:
                shutil.rmtree(folder)
                break
            except PermissionError:
                if time.monotonic() >= deadline:
                    break
                time.sleep(0.5)
