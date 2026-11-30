[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$PortableZip)
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA' -or -not [Environment]::Is64BitProcess) {
    throw 'Run with 64-bit powershell.exe -STA.'
}

$work = Join-Path ([IO.Path]::GetTempPath()) ('local-ai-client-test-' + [guid]::NewGuid().ToString('N'))
$package = Join-Path $work 'client'
$site = Join-Path $work 'site'
New-Item -ItemType Directory -Path $site -Force | Out-Null
$window = $null
$views = @()
$originalContext = [Threading.SynchronizationContext]::Current
function Await-UI($Task) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not $Task.IsCompleted) {
        if ($clock.Elapsed.TotalSeconds -gt 30) { throw 'Timed out waiting for WebView2.' }
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
    }
    $Task.GetAwaiter().GetResult()
}

try {
    Expand-Archive -LiteralPath $PortableZip -DestinationPath $package
    Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Windows.Forms
    # WebView2 posts its continuations to the STA thread pumped by Await-UI.
    [Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new())
    Add-Type -Path (Join-Path $package 'Microsoft.Web.WebView2.Core.dll')
    Add-Type -Path (Join-Path $package 'Microsoft.Web.WebView2.Wpf.dll')
    $exe = [Reflection.Assembly]::LoadFrom((Join-Path $package 'LocalAIAgentClient.exe'))
    $profileMethod = $exe.GetType('LocalAIAgentClient.Routes').GetMethod('Profile', [Reflection.BindingFlags]'NonPublic,Static')
    [Microsoft.Web.WebView2.Core.CoreWebView2Environment]::SetLoaderDllFolderPath((Join-Path $package 'runtimes\win-x64\native'))
    $folder = Join-Path $work 'WebView2'
    $env2 = Await-UI ([Microsoft.Web.WebView2.Core.CoreWebView2Environment]::CreateAsync($null,$folder,$null))
    $release = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full').Release
    $os = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion'
    Write-Output "Windows build $($os.CurrentBuildNumber).$($os.UBR); .NET Framework release $release; PowerShell $($PSVersionTable.PSVersion); WebView2 $($env2.BrowserVersionString)"
    [IO.File]::WriteAllText((Join-Path $site 'index.html'), '<!doctype html><title>Profile probe</title>')
    $window = New-Object Windows.Window
    $panel = New-Object Windows.Controls.Grid
    $window.Content = $panel
    $window.Show()
    $names = @('local','picker-test')
    foreach ($account in 'test-a','test-b') {
        foreach ($id in 1..5) { $names += $profileMethod.Invoke($null,@($account,[string]$id)) }
    }
    foreach ($name in $names) {
        $view = New-Object Microsoft.Web.WebView2.Wpf.WebView2
        $views += $view
        [void]$panel.Children.Add($view)
        $options = $env2.CreateCoreWebView2ControllerOptions()
        $options.ProfileName = $name
        $options.IsInPrivateModeEnabled = ($name -eq 'picker-test')
        Await-UI ($view.EnsureCoreWebView2Async($env2,$options))
        $core = $view.CoreWebView2
        if ($core.Profile.ProfileName -ne $name -or $core.Profile.IsInPrivateModeEnabled -ne $options.IsInPrivateModeEnabled) {
            throw "Unexpected profile: $name"
        }
        $core.SetVirtualHostNameToFolderMapping('profile.example',$site,[Microsoft.Web.WebView2.Core.CoreWebView2HostResourceAccessKind]::DenyCors)
        $core.Navigate('https://profile.example/index.html')
        $clock = [Diagnostics.Stopwatch]::StartNew()
        do {
            [Windows.Forms.Application]::DoEvents()
            $ready = Await-UI ($core.ExecuteScriptAsync("document.title === 'Profile probe'"))
            if ($clock.Elapsed.TotalSeconds -gt 15) { throw "Navigation timed out: $name" }
        } until ($ready -eq 'true')
        $previous = Await-UI ($core.ExecuteScriptAsync("localStorage.getItem('same-key')"))
        if ($previous -ne 'null') { throw "Storage leaked into $name" }
        [void](Await-UI ($core.ExecuteScriptAsync("localStorage.setItem('same-key','$name')")))
        if ($name -notin 'local','picker-test') {
            [void](Await-UI ($core.ExecuteScriptAsync("window.draft = 'unsaved'")))
            $view.Visibility = [Windows.Visibility]::Collapsed
            [Windows.Forms.Application]::DoEvents()
            if (-not (Await-UI ($core.TrySuspendAsync())) -or -not $core.IsSuspended) { throw "Hidden node did not suspend: $name" }
        }
    }
    foreach ($view in $views) {
        if ($view.Visibility -eq [Windows.Visibility]::Collapsed) {
            $view.CoreWebView2.Resume()
            $view.Visibility = [Windows.Visibility]::Visible
            $draft = Await-UI ($view.CoreWebView2.ExecuteScriptAsync("window.draft === 'unsaved'"))
            if ($draft -ne 'true') { throw 'The resumed node lost its in-memory draft' }
        }
        $value = (Await-UI ($view.CoreWebView2.ExecuteScriptAsync("localStorage.getItem('same-key')"))) | ConvertFrom-Json
        if ($value -ne $view.CoreWebView2.Profile.ProfileName) { throw 'Profile storage value changed' }
    }
    Write-Output 'Passed: one environment, local profile, private picker, ten node profiles, independent storage values, hidden node suspension and resumed drafts.'
} finally {
    foreach ($view in $views) { $view.Dispose() }
    if ($window) { $window.Close() }
    [Threading.SynchronizationContext]::SetSynchronizationContext($originalContext)
    # WebView2 can still hold its profile files briefly after disposal.
    if (Test-Path $work) {
        try { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction Stop }
        catch { Write-Warning "Test folder: $work. $($_.Exception.Message)" }
    }
}
