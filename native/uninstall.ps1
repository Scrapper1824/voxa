<#
Removes Voxa (native). Your data in %USERPROFILE%\.voxa is never touched.
Run:  powershell -ExecutionPolicy Bypass -File native\uninstall.ps1
Parameters (all optional, mainly for testing):
  -InstallDir   folder to remove   (default %LOCALAPPDATA%\Programs\VoxaNative)
  -ShortcutDir  folder holding the single Voxa.lnk to remove
                (default: Start menu Programs folder and the Desktop)
  -SkipRunKey   leave the VoxaNative Run value alone
  -KeepWebView  keep %LOCALAPPDATA%\VoxaNative (WebView2 cache)
#>
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\VoxaNative'),
    [string]$ShortcutDir,
    [switch]$SkipRunKey,
    [switch]$KeepWebView
)
$ErrorActionPreference = 'Stop'
$full = [IO.Path]::GetFullPath($InstallDir).TrimEnd('\')
$prefix = $full + '\'

foreach ($p in @(Get-Process -Name Voxa -ErrorAction SilentlyContinue)) {
    $path = $null; try { $path = $p.Path } catch {}
    if ($path -and $path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        Write-Host "Stopping Voxa (pid $($p.Id))"
        try { $p.Kill() } catch {}
        [void]$p.WaitForExit(10000)
    }
}

if (Test-Path $full) {
    Remove-Item -LiteralPath $full -Recurse -Force
    Write-Host "Removed $full"
}

# Remove only shortcuts that point at our exe, so an Electron "Voxa" shortcut is left alone.
function Remove-VoxaShortcut([string]$dir) {
    $f = Join-Path $dir 'Voxa.lnk'
    if (-not (Test-Path $f)) { return }
    $target = (New-Object -ComObject WScript.Shell).CreateShortcut($f).TargetPath
    if ($target -and $target.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $f -Force
        Write-Host "Removed $f"
    }
}
if ($ShortcutDir) {
    Remove-VoxaShortcut $ShortcutDir
} else {
    Remove-VoxaShortcut (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs')
    Remove-VoxaShortcut ([Environment]::GetFolderPath('Desktop'))
}

if (-not $SkipRunKey) {
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if (Get-ItemProperty -Path $key -Name VoxaNative -ErrorAction SilentlyContinue) {
        Remove-ItemProperty -Path $key -Name VoxaNative
        Write-Host 'Removed the VoxaNative startup entry'
    }
}

if (-not $KeepWebView) {
    $wv = Join-Path $env:LOCALAPPDATA 'VoxaNative'
    if (Test-Path $wv) { Remove-Item -LiteralPath $wv -Recurse -Force -ErrorAction SilentlyContinue }
}
Write-Host 'Done. Your data in ~\.voxa was left in place.'
