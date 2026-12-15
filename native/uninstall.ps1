<#
Removes Voxa (native). Your data in %USERPROFILE%\.voxa is never touched.
Run:  powershell -ExecutionPolicy Bypass -File native\uninstall.ps1
Parameters (all optional, mainly for testing):
  -InstallDir   folder to remove, leaf must be VoxaNative (default %LOCALAPPDATA%\Programs\VoxaNative)
  -ShortcutDir  folder holding the single Voxa.lnk to remove
                (default: Start menu Programs folder and the Desktop)
  -SkipRunKey   leave the VoxaNative Run value alone
  -KeepWebView  keep %LOCALAPPDATA%\VoxaNative (WebView2 cache)
  -Force        allow an -InstallDir whose folder name is not VoxaNative
#>
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\VoxaNative'),
    [string]$ShortcutDir,
    [switch]$SkipRunKey,
    [switch]$KeepWebView,
    [switch]$Force
)
$ErrorActionPreference = 'Stop'
try {
    if ([string]::IsNullOrWhiteSpace($InstallDir)) { throw 'InstallDir is empty.' }
    $full = [IO.Path]::GetFullPath($InstallDir).TrimEnd('\')
    if ($full.Length -le 3 -or [IO.Path]::GetPathRoot($full).TrimEnd('\') -eq $full) { throw "Refusing to use a drive root as InstallDir: $full" }
    if (-not $Force -and (Split-Path -Leaf $full) -ne 'VoxaNative') { throw "InstallDir '$full' is not named VoxaNative. Pass -Force if you really want it." }
    $prefix = $full + '\'

    $procs = @(Get-CimInstance Win32_Process -Filter "Name='Voxa.exe'" | Where-Object {
        $_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) })
    foreach ($p in $procs) { Write-Host "Stopping Voxa (pid $($p.ProcessId))"; Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue }
    $deadline = (Get-Date).AddSeconds(5)
    while (@($procs | Where-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }).Count -gt 0) {
        if ((Get-Date) -gt $deadline) { throw 'Could not stop Voxa. Close it from its tray icon and run this again.' }
        Start-Sleep -Milliseconds 200
    }

    if (Test-Path $full) {
        try { Remove-Item -LiteralPath $full -Recurse -Force } catch { throw "Could not remove $full (a file is in use?). Close Voxa and run this again. $($_.Exception.Message)" }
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
} catch {
    Write-Host "Uninstall failed: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
