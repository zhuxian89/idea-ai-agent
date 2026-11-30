# Launches the real client in isolated data directories and saves full-screen PNGs of each state.
# Run in a Windows PowerShell 5.1 desktop session: capture-screens.ps1 -Exe <LocalAIAgentClient.exe> -Out <dir>
param([Parameter(Mandatory)][string]$Exe, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing, System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Win { 
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
'@
[void][Win]::SetProcessDPIAware()
New-Item -ItemType Directory -Force $Out | Out-Null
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
function Click-Name($process, [string]$name) {
    $root = [Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)
    $condition = New-Object Windows.Automation.PropertyCondition ([Windows.Automation.AutomationElement]::NameProperty), $name
    $element = $root.FindFirst([Windows.Automation.TreeScope]::Descendants, $condition)
    if (-not $element) { throw "Control not found: $name" }
    $element.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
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
    } finally { Stop-Client $process }
}

try {
    # First run: choose a device.
    Scenario 'welcome-light' $false 'normal' 4 { param($r) } { param($p) Verify-Resize $p '打开工作台' }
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
        Scenario 'connected-light' $false 'normal' 7 $connected { param($p) Verify-Resize $p '本机，已连接' }
        Scenario 'connected-dark-max' $true 'max' 7 $connected
    } finally { if ($server -and -not $server.HasExited) { $server.Kill() } }
    # Real first-run download: frames while the standalone backend downloads.
    Write-Host '== downloading'
    SetTheme $false
    $root = NewRoot
    'local' | Set-Content (Join-Path $root 'client\last-mode') -NoNewline
    $process = Start-Client $root
    try {
        Place $process 'normal'
        for ($i = 1; $i -le 3; $i++) { Start-Sleep -Seconds 2; Shot "downloading-$i" }
    } finally { Stop-Client $process }
} finally {
    if ($null -ne $originalTheme) { Set-ItemProperty $personalize -Name AppsUseLightTheme -Value $originalTheme -Type DWord }
}
