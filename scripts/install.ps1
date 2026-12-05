[CmdletBinding()]
param(
    [string]$Version = "",
    [string]$Prefix = "",
    [switch]$DeferStart,
    [string]$BundledDownloader = "",
    [scriptblock]$BeforeInstall
)

# The desktop client ships this entry and its matching downloader together.
if ($BundledDownloader) {
    & $BundledDownloader -Version $Version -Prefix $Prefix -DeferStart:$DeferStart -BeforeInstall $BeforeInstall
    return
}

# Invoke-Expression receives the BOM as a character when reading raw GitHub content.
$Source = Invoke-RestMethod "https://raw.githubusercontent.com/zhuxian89/local-ai-agent/main/scripts/standalone/download.ps1" -ErrorAction Stop
$Options = @{}
if ($BeforeInstall) { $Options.BeforeInstall = $BeforeInstall }
& ([scriptblock]::Create($Source.TrimStart([char]0xFEFF))) -Version $Version -Prefix $Prefix -DeferStart:$DeferStart @Options
