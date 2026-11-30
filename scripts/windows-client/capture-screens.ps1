# Launches the real client in isolated data directories and saves full-screen PNGs of each state.
# Run in a Windows PowerShell 5.1 desktop session: capture-screens.ps1 -Exe <LocalAIAgentClient.exe> -Out <dir>
[CmdletBinding(DefaultParameterSetName='All')]
param(
    [Parameter(Mandatory,Position=0)][string]$Exe,
    [Parameter(Mandatory,Position=1)][string]$Out,
    [Parameter(ParameterSetName='InstallClose')][switch]$InstallCloseOnly,
    [Parameter(ParameterSetName='MaxButton')][switch]$MaxButtonOnly
)
$ErrorActionPreference = 'Stop'
if (Get-Process LocalAIAgentClient -ErrorAction SilentlyContinue) { throw 'Close the client in the test user session first.' }
Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Win { 
  [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
  [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
  [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr wParam, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
'@
[void][Win]::SetProcessDPIAware()
$Out = (New-Item -ItemType Directory -Force $Out).FullName
$Exe = (Resolve-Path $Exe).Path
$screen = [Windows.Forms.Screen]::PrimaryScreen.Bounds
"screen $($screen.Width)x$($screen.Height)" | Tee-Object -FilePath (Join-Path $Out 'screen.txt')
$personalize = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize'
$originalTheme = (Get-ItemProperty $personalize -ErrorAction SilentlyContinue).AppsUseLightTheme

function Shot([string]$name) {
    $bitmap = New-Object Drawing.Bitmap $screen.Width, $screen.Height
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($screen.Location, [Drawing.Point]::Empty, $screen.Size)
    $bitmap.Save((Join-Path $Out "$name.png"), [Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $bitmap.Dispose()
}
function SetTheme([bool]$dark) {
    if (-not (Test-Path $personalize)) { New-Item -Path $personalize -Force | Out-Null }
    Set-ItemProperty $personalize -Name AppsUseLightTheme -Value ([int](-not $dark)) -Type DWord
}
function NewRoot {
    $root = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
    foreach ($d in 'client', 'remote', 'backend', 'data') { New-Item -ItemType Directory -Force (Join-Path $root $d) | Out-Null }
    $root
}
function Start-Client($root, [hashtable]$extra = @{}) {
    $info = New-Object Diagnostics.ProcessStartInfo $Exe
    $info.UseShellExecute = $false
    $info.EnvironmentVariables['LOCAL_AI_CLIENT_SKIP_UPDATE_CHECK'] = '1'
    $info.EnvironmentVariables['LOCAL_AI_CLIENT_DATA_DIR'] = Join-Path $root 'client'
    $info.EnvironmentVariables['LOCAL_AI_CLIENT_BACKEND_PREFIX'] = Join-Path $root 'backend'
    $info.EnvironmentVariables['IDE_AGENT_REMOTE_HOST_DIR'] = Join-Path $root 'remote'
    $info.EnvironmentVariables['IDE_AGENT_DATA_DIR'] = Join-Path $root 'data'
    $info.EnvironmentVariables['MINDFS_AGENTS_CONFIG'] = Join-Path $root 'agents.json'
    foreach ($key in $extra.Keys) { $info.EnvironmentVariables[$key] = $extra[$key] }
    $process = [Diagnostics.Process]::Start($info)
    $deadline = (Get-Date).AddSeconds(30)
    while ($process.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 200; $process.Refresh() }
    if ($process.MainWindowHandle -eq 0) { throw 'Client window did not appear' }
    $process
}
function Place($process, [string]$mode) {
    $h = $process.MainWindowHandle
    if ($mode -eq 'max') { [void][Win]::ShowWindow($h, 3) }
    elseif ($mode -eq 'small') { [void][Win]::MoveWindow($h, 20, 20, 560, 460, $true) }
    else { [void][Win]::MoveWindow($h, 20, 20, [Math]::Min(1100, $screen.Width - 40), [Math]::Min(720, $screen.Height - 80), $true) }
    [void][Win]::SetForegroundWindow($h)
}
function Control-ByName($process, [string[]]$name, [switch]$Absent) {
    $root = [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    $conditions = @(foreach ($label in $name) {
        [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $label)
    })
    $condition = if ($conditions.Count -eq 1) { $conditions[0] } else {
        [Windows.Automation.OrCondition]::new([Windows.Automation.Condition[]]$conditions)
    }
    $deadline = (Get-Date).AddSeconds(20)
    do {
        $element = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
        if ($Absent) { if (-not $element) { return } }
        elseif ($element) { return $element }
        Start-Sleep -Milliseconds 100
    } while ((Get-Date) -lt $deadline)
    throw "Timed out waiting for UI control: $($name -join ' or ') (expected absent=$Absent)"
}
function Click-Name($process, [string]$name) {
    (Control-ByName $process $name).GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Verify-Resize($process, [string]$readyName) {
    $window = [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    $condition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty, $readyName)
    $deadline = (Get-Date).AddSeconds(20)
    while (-not $window.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)) {
        if ((Get-Date) -ge $deadline) { throw "Missing resize test page: $readyName" }
        Start-Sleep -Milliseconds 150
    }
    python (Join-Path $PSScriptRoot 'verify-window-resize.py') ($process.MainWindowHandle.ToInt64())
    if ($LASTEXITCODE -ne 0) { throw "Mouse resize failed on $readyName" }
}
function Close-AndWait($process) {
    if (-not $process.CloseMainWindow()) { throw "Could not request last window close (PID $($process.Id))" }
    if (-not $process.WaitForExit(30000)) { throw "Process still running 30 seconds after close request (PID $($process.Id))" }
}
function Verify-Placement {
    $work = NewRoot
    $p = Start-Client $work
    try {
        Place $p 'small'
        $before = New-Object Win+Rect
        if (-not [Win]::GetWindowRect($p.MainWindowHandle, [ref]$before)) { throw 'Cannot read initial bounds' }
        [void][Win]::ShowWindow($p.MainWindowHandle, 3)
        Close-AndWait $p
        $p = Start-Client $work
        if (-not [Win]::IsZoomed($p.MainWindowHandle)) { throw 'Maximized state was lost' }
        [void][Win]::ShowWindow($p.MainWindowHandle, 9)
        $after = New-Object Win+Rect
        if (-not [Win]::GetWindowRect($p.MainWindowHandle, [ref]$after)) { throw 'Cannot read restored bounds' }
        foreach ($edge in 'Left','Top','Right','Bottom') {
            if ([Math]::Abs($before.$edge - $after.$edge) -gt 2) { throw "Restored $edge differs from initial bounds" }
        }
        Shot 'restored-window'
    } finally { Stop-Client $p }
}
function Verify-MaxButton($process) {
    $version = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    $build = [int]$version.CurrentBuildNumber
    $report = Join-Path $Out 'screen.txt'
    "Maximize check: Windows $($version.InstallationType) build $build, EXE SHA256 $((Get-FileHash -LiteralPath $Exe).Hash)" | Tee-Object -FilePath $report -Append
    if ($build -lt 22000) {
        "Skipped maximize and snap check: Windows build $build is below 22000" | Tee-Object -FilePath $report -Append
        return
    }
    $original = [Windows.Forms.Cursor]::Position
    try {
        foreach ($expectMaximized in $true, $false) {
            # IsZoomed changes before the maximize animation finishes moving the caption buttons.
            if (-not $expectMaximized) { Start-Sleep -Milliseconds 500 }
            $box = (Control-ByName $process '最大化或还原').Current.BoundingRectangle
            $x = [int]($box.Left + $box.Width / 2)
            $y = [int]($box.Top + $box.Height / 2)
            $point = [IntPtr](($x -band 65535) -bor (($y -band 65535) -shl 16))
            if ([Win]::SendMessage($process.MainWindowHandle, 0x84, [IntPtr]::Zero, $point).ToInt32() -ne 9) {
                throw 'The maximize button does not return HTMAXBUTTON'
            }
            [Windows.Forms.Cursor]::Position = New-Object Drawing.Point $x,$y
            if ($expectMaximized) { Start-Sleep -Seconds 2; Shot 'maximize-hover' }
            [Win]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero)
            try {
                if ($expectMaximized) { Start-Sleep -Milliseconds 200; Shot 'maximize-pressed' }
            } finally { [Win]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero) }
            $deadline = (Get-Date).AddSeconds(5)
            while (($maximized = [Win]::IsZoomed($process.MainWindowHandle)) -ne $expectMaximized -and (Get-Date) -lt $deadline) {
                Start-Sleep -Milliseconds 100
            }
            "After mouse click: IsZoomed=$maximized (expected $expectMaximized)" | Tee-Object -FilePath $report -Append
            if ($maximized -ne $expectMaximized) { throw "Mouse click did not set maximized=$expectMaximized" }
        }
    } finally { [Windows.Forms.Cursor]::Position = $original }
}
function Stop-Client($process) {
    if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
}
function Scenario([string]$name, [bool]$dark, [string]$place, [int]$wait, [scriptblock]$prepare, [scriptblock]$after = $null, [hashtable]$extra = @{}) {
    Write-Host "== $name"
    SetTheme $dark
    $root = NewRoot
    & $prepare $root
    $process = Start-Client $root $extra
    try {
        Place $process $place
        Start-Sleep -Seconds $wait
        Shot $name
        if ($after) { & $after $process }
    } catch {
        Shot "$name-failed"
        throw
    } finally { Stop-Client $process }
}

function Verify-InstallClose {
    Write-Host '== close during backend installation'
    $root = NewRoot
    'local' | Set-Content (Join-Path $root 'client\last-mode') -NoNewline
    $process = Start-Client $root
    try {
        Place $process 'normal'
        $stages = '正在下载本机后台…', '正在安装本机后台…'
        if (-not $InstallCloseOnly) {
            $null = Control-ByName $process $stages
            for ($i = 1; $i -le 3; $i++) { Shot "downloading-$i"; Start-Sleep -Milliseconds 150 }
        }
        $stage = (Control-ByName $process $stages).Current.Name
        "Requesting last window close during: $stage" | Tee-Object -FilePath (Join-Path $Out 'screen.txt') -Append
        Close-AndWait $process
    } finally { Stop-Client $process }
}

if ($InstallCloseOnly) { Verify-InstallClose; return }
if ($MaxButtonOnly) {
    $process = Start-Client (NewRoot)
    try {
        Place $process 'normal'
        Verify-MaxButton $process
    } finally { Stop-Client $process }
    return
}
try {
    Verify-Placement
    # First run: choose a device.
    Scenario 'welcome-light' $false 'normal' 4 { param($r) } { param($p) Verify-Resize $p '打开工作台'; Verify-MaxButton $p }
    Scenario 'welcome-dark' $true 'normal' 4 { param($r) }
    Scenario 'welcome-small' $false 'small' 4 { param($r) }
    Scenario 'welcome-max-dark' $true 'max' 4 { param($r) }
    # Backend installed but stopped.
    $stopped = { param($r) 'local' | Set-Content (Join-Path $r 'client\last-mode') -NoNewline; New-Item -ItemType File (Join-Path $r 'backend\local-ai-agent.exe') | Out-Null }
    Scenario 'stopped-light' $false 'normal' 5 $stopped {
        param($p) Click-Name $p '窗口菜单'; Start-Sleep -Seconds 1; Shot 'menu-light'
    }
    Scenario 'stopped-dark' $true 'normal' 5 $stopped
    # Backend missing and the temp directory unusable: install error with retry.
    $broken = Join-Path ([IO.Path]::GetTempPath()) 'not-a-directory.tmp'
    Set-Content $broken 'x'
    Scenario 'install-error-light' $false 'normal' 8 { param($r) 'local' | Set-Content (Join-Path $r 'client\last-mode') -NoNewline } $null @{ TEMP = $broken; TMP = $broken }
    Scenario 'install-error-dark' $true 'normal' 8 { param($r) 'local' | Set-Content (Join-Path $r 'client\last-mode') -NoNewline } $null @{ TEMP = $broken; TMP = $broken }
    # Remote mode: the Relay sign-in page under the real title bar.
    Scenario 'remote-light' $false 'normal' 10 { param($r) 'relay' | Set-Content (Join-Path $r 'client\last-mode') -NoNewline } {
        param($p) Click-Name $p '窗口菜单'; Start-Sleep -Seconds 1; Shot 'remote-menu-light'
    }
    Scenario 'remote-small-dark' $true 'small' 10 { param($r) 'relay' | Set-Content (Join-Path $r 'client\last-mode') -NoNewline }
    # Connected local workbench served by a loopback fixture.
    $server = Start-Process -PassThru -WindowStyle Hidden python -ArgumentList (Join-Path $PSScriptRoot 'capture-backend.py'), '47615'
    try {
        Start-Sleep -Seconds 2
        $connected = {
            param($r)
            'local' | Set-Content (Join-Path $r 'client\last-mode') -NoNewline
            New-Item -ItemType File (Join-Path $r 'backend\local-ai-agent.exe') | Out-Null
            '{"protocol":1,"mode":"standalone","url":"http://127.0.0.1:47615","token":"test"}' | Set-Content (Join-Path $r 'remote\host.json') -NoNewline -Encoding ASCII
        }
        Scenario 'connected-light' $false 'normal' 7 $connected {
            param($p)
            Verify-Resize $p '本机，已连接'
            Click-Name $p 'Download fixture'
            $progress = (Control-ByName $p 'fixture.bin').GetCurrentPattern([Windows.Automation.RangeValuePattern]::Pattern)
            $initial = $progress.Current.Value
            $deadline = (Get-Date).AddSeconds(5)
            while ($progress.Current.Value -le $initial) {
                if ((Get-Date) -ge $deadline) { throw 'Download progress did not advance' }
                Start-Sleep -Milliseconds 100
            }
            Shot 'attachment-progress'
            Click-Name $p '取消下载 fixture.bin'
            Control-ByName $p '取消下载 fixture.bin' -Absent
            Control-ByName $p 'fixture.bin' -Absent
        }
        Scenario 'connected-dark-max' $true 'max' 7 $connected
    } finally { if ($server -and -not $server.HasExited) { $server.Kill() } }
    SetTheme $false
    Verify-InstallClose
} finally {
    if ($null -ne $originalTheme) { Set-ItemProperty $personalize -Name AppsUseLightTheme -Value $originalTheme -Type DWord }
}
