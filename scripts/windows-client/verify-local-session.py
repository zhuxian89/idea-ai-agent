"""Exercise a WebView2 shortcut and attachment renewal in the built Windows client."""
import argparse
from collections import Counter
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
import shutil
from pathlib import Path
import subprocess
import tempfile
import threading
import time


def powershell(script, **variables):
    return subprocess.run(["powershell.exe", "-NoProfile", "-NonInteractive", "-Command", script],
                          env=dict(os.environ, **variables), check=True, creationflags=subprocess.CREATE_NO_WINDOW)


def wait_for_text(process, name, invoke=False):
    powershell("""
        $ErrorActionPreference = 'Stop'
        Add-Type -AssemblyName UIAutomationClient
        $condition = [Windows.Automation.PropertyCondition]::new(
            [Windows.Automation.AutomationElement]::NameProperty, $env:TEST_LABEL)
        $deadline = [DateTime]::UtcNow.AddSeconds(45)
        do {
            $p = Get-Process -Id $env:TEST_PID
            if ($p.MainWindowHandle -ne 0) {
                $root = [Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
                $element = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
                if ($element) {
                    if ($env:TEST_INVOKE -eq 'yes') { $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
                    exit 0
                }
            }
            Start-Sleep -Milliseconds 100
        } while ([DateTime]::UtcNow -lt $deadline)
        throw "Window did not show $env:TEST_LABEL"
    """, TEST_PID=str(process.pid), TEST_LABEL=name, TEST_INVOKE="yes" if invoke else "no")


def verify_webview_shortcut(process):
    powershell("""
        $ErrorActionPreference = 'Stop'
        Add-Type -AssemblyName UIAutomationClient
        $shell = New-Object -ComObject WScript.Shell
        if (-not $shell.AppActivate([int]$env:TEST_PID)) { throw 'Cannot activate the client' }
        $element = [Windows.Automation.AutomationElement]
        $root = $element::FromHandle((Get-Process -Id $env:TEST_PID).MainWindowHandle)
        $condition = [Windows.Automation.PropertyCondition]::new($element::NameProperty, 'Shortcut focus')
        $window = $root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern)
        foreach ($state in 'Maximized', 'Normal') {
            $editor = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
            if (-not $editor) { throw 'WebView2 editor is missing' }
            $editor.SetFocus()
            $deadline = [DateTime]::UtcNow.AddSeconds(5)
            while (-not $editor.Current.HasKeyboardFocus) {
                if ([DateTime]::UtcNow -ge $deadline) { throw 'WebView2 editor did not receive focus' }
                Start-Sleep -Milliseconds 50
            }
            $shell.SendKeys('{F11}')
            $deadline = [DateTime]::UtcNow.AddSeconds(5)
            while ($window.Current.WindowVisualState.ToString() -ne $state) {
                if ([DateTime]::UtcNow -ge $deadline) { throw "F11 did not set the host window to $state" }
                Start-Sleep -Milliseconds 50
            }
        }
    """, TEST_PID=str(process.pid))


def verify(executable, root):
    client = root / "client"
    remote = root / "remote"
    prefix = root / "backend"
    for directory in (client, remote, prefix):
        directory.mkdir()
    (client / "last-mode").write_text("local")
    damaged = b"invalid DPAPI record"
    (client / "relay.accounts").write_bytes(damaged)
    # Simulate an installed backend so a failed probe cannot trigger online installation.
    # where.exe accepts the launch and exits without starting a server.
    shutil.copyfile(Path(os.environ["SystemRoot"]) / "System32" / "where.exe", prefix / "local-ai-agent.exe")
    offline = threading.Event()
    short_outage = threading.Event()
    recovered_probe = threading.Event()
    first_failed_probe = None
    opened = threading.Event()
    counts = Counter()
    attachment = "/p/test/api/file?raw=1&download=1&path=test.txt"

    class Backend(BaseHTTPRequestHandler):
        def do_GET(self):
            nonlocal first_failed_probe
            if offline.is_set():
                self.send_error(503)
                return
            if short_outage.is_set() and self.path == "/" and not self.headers.get("Cookie"):
                now = time.monotonic()
                if first_failed_probe is None:
                    first_failed_probe = now
                if now - first_failed_probe < 4:
                    self.send_error(503)
                    return
                recovered_probe.set()
            if self.path == "/?ide_token=test":
                counts["login"] += 1
                self.send_response(303)
                self.send_header("Set-Cookie", "fixture=yes; Path=/; HttpOnly")
                self.send_header("Location", "/")
                self.end_headers()
                return
            status, body = 404, b""
            if self.path == "/":
                status = 200 if self.headers.get("Cookie") == "fixture=yes" else 401
                body = b"<html><body>Workbench</body></html>"
                if status == 200 and counts["login"] == 1:
                    body = (f'<input aria-label="Shortcut focus"><a download href="{attachment}">file</a>'
                            '<button onclick="document.querySelector(\'input\').value=\'Unsaved draft\'">Fill draft</button>'
                            '<button onclick="this.textContent=document.querySelector(\'input\').value">Read draft</button><script>'
                            'async function tick(){if(await (await fetch("/ready")).text()==="yes")'
                            'document.querySelector("a").click();else setTimeout(tick,100)}tick()</script>').encode()
            elif self.path == "/ready":
                status, body = 200, b"yes" if opened.is_set() else b"no"
            elif self.path == attachment:
                counts["attachment"] += 1
                status = 401
            self.send_response(status)
            self.send_header("Content-Type", "text/html")
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(body)

    env = dict(os.environ, LOCAL_AI_CLIENT_DATA_DIR=str(client), LOCAL_AI_CLIENT_BACKEND_PREFIX=str(prefix),
               LOCAL_AI_CLIENT_SKIP_UPDATE_CHECK="1",
               IDE_AGENT_REMOTE_HOST_DIR=str(remote), IDE_AGENT_DATA_DIR=str(root / "data"),
               MINDFS_AGENTS_CONFIG=str(root / "agents.json"))
    with ThreadingHTTPServer(("127.0.0.1", 0), Backend) as server:
        origin = f"http://127.0.0.1:{server.server_port}"
        (remote / "host.json").write_text(json.dumps(dict(protocol=1, mode="standalone", url=origin, token="test")))
        threading.Thread(target=server.serve_forever, daemon=True).start()
        process = subprocess.Popen([str(executable)], env=env)
        try:
            wait_for_text(process, "本机，已连接")
            wait_for_text(process, "Shortcut focus")
            verify_webview_shortcut(process)
            wait_for_text(process, "Fill draft", invoke=True)
            short_outage.set()
            if not recovered_probe.wait(20):
                raise AssertionError("No successful health probe after the four-second outage")
            short_outage.clear()
            wait_for_text(process, "Read draft", invoke=True)
            wait_for_text(process, "Unsaved draft")
            if counts["login"] != 1:
                raise AssertionError("Short outage triggered another sign-in")
            opened.set()
            wait_for_text(process, "本机认证失败")
            if counts != {"login": 2, "attachment": 2}:
                raise AssertionError(f"Unexpected requests: {counts}")
            if (client / "relay.accounts").read_bytes() != damaged:
                raise AssertionError("Damaged account record changed")
            offline.set()
            wait_for_text(process, "本机后台尚未运行")
            offline.clear()
            wait_for_text(process, "本机，已连接")
            offline.set()
            wait_for_text(process, "本机后台尚未运行")
            wait_for_text(process, "启动本机后台", invoke=True)
            wait_for_text(process, "本机后台启动失败")
            wait_for_text(process, "重新启动", invoke=True)
            offline.clear()
            wait_for_text(process, "本机，已连接")
        finally:
            try:
                powershell("$p = Get-Process -Id $env:TEST_PID -ErrorAction SilentlyContinue; if ($p) { [void]$p.CloseMainWindow() }", TEST_PID=str(process.pid))
                process.wait(timeout=10)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait()
                raise AssertionError("The client remained alive after closing its last window")
            server.shutdown()


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("client", type=Path, help="LocalAIAgentClient.exe from the unpacked build")
    args = parser.parse_args()
    powershell("if (Get-Process LocalAIAgentClient -ErrorAction SilentlyContinue) { throw 'Close the client first.' }; exit 0")
    folder = Path(tempfile.mkdtemp())
    try:
        verify(args.client.resolve(strict=True), folder)
    finally:
        # WebView2 may still be releasing profile files after the client exits.
        deadline = time.monotonic() + 10
        while True:
            try:
                shutil.rmtree(folder)
                break
            except PermissionError as error:
                if error.winerror != 32 or time.monotonic() >= deadline:
                    raise
                time.sleep(0.1)
    print("Passed: local startup with damaged accounts, WebView2 F11 enter and exit, draft retained across a short outage, attachment 401, one renewal, repeated 401 shown, backend loss and recovery without a file change, startup timeout and retry.")
